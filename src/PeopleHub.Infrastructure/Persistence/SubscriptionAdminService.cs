using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PeopleHub.Application.Common.Tenancy;
using PeopleHub.Domain.Entities;
namespace PeopleHub.Infrastructure.Persistence;

/// <summary>Platform-staff plan catalogue, plan assignment and usage snapshots (ADR-0023 stage 6, US-SUB-001/002/004). No invoices, no payment, no price rule: prices are placeholders for the owner. Every call is guarded on IsPlatform.</summary>
public sealed class SubscriptionAdminService(AppDbContext db, ITenantContext tenant)
{
    static readonly Regex CodeRx = new("^[A-Z0-9][A-Z0-9-]{1,19}$", RegexOptions.Compiled);
    void Guard() { if (!tenant.IsPlatform) throw new DomainException("err.platformOnly"); }
    public async Task<List<Plan>> PlansAsync() { Guard(); return await db.Set<Plan>().AsNoTracking().OrderBy(x => x.Id).ToListAsync(); }
    public async Task<Dictionary<int, Plan>> AssignmentsAsync()
    {
        Guard();
        var subs = await db.Set<CompanySubscription>().AsNoTracking().ToListAsync(); var plans = await db.Set<Plan>().AsNoTracking().ToDictionaryAsync(x => x.Id);
        return subs.Where(s => plans.ContainsKey(s.PlanId)).ToDictionary(s => s.CompanyId, s => plans[s.PlanId]);
    }
    public async Task AddPlanAsync(string code, string name, int maxActiveEmployees, decimal monthlyPrice, string actor, int gracePercent = 10, int graceDays = 30)
    {
        Guard(); code = (code ?? "").Trim().ToUpperInvariant(); name = (name ?? "").Trim();
        if (!CodeRx.IsMatch(code) || name.Length is 0 or > 80 || maxActiveEmployees is < 0 or > 100000 || monthlyPrice is < 0 or > 1000000 || decimal.Round(monthlyPrice, 2) != monthlyPrice || gracePercent is < 0 or > 100 || graceDays is < 0 or > 365) throw new DomainException("err.required");
        if (await db.Set<Plan>().AnyAsync(x => x.Code == code)) throw new DomainException("err.required");
        db.Add(new Plan { Code = code, Name = name, MaxActiveEmployees = maxActiveEmployees, MonthlyPrice = monthlyPrice, GracePercent = gracePercent, GraceDays = graceDays });
        db.Add(new PlatformAuditLog { At = DateTime.UtcNow, Actor = Who(actor), Action = "PlanAdded", CompanyId = 0, TenantSlug = "", Reason = $"{code}: max {maxActiveEmployees} active employees (0 = unlimited), price placeholder {monthlyPrice}" });
        await db.SaveChangesAsync();
    }
    /// <summary>US-SUB-001 approved catalogue (Ahmed, 2026-11-30): per month billed annually in EGP, NOT FINAL. Idempotent: a code that exists is never changed. Returns the number added. Runs at start-up with no staff sign-in, so it has no platform guard and is not reachable from a request.</summary>
    public async Task<int> EnsureDefaultPlansAsync()
    {
        var defaults = new (string Code, string Name, int Cap, decimal Price, bool Quote)[] { ("STARTER", "Starter (up to 25 employees)", 25, 900m, false), ("GROWTH", "Growth (up to 100 employees)", 100, 2900m, false), ("BUSINESS", "Business (up to 300 employees)", 300, 7500m, false), ("QUOTE", "Above 300 employees or Gulf: quote only", 0, 0m, true) };
        var have = (await db.Set<Plan>().Select(p => p.Code).ToListAsync()).ToHashSet(); var n = 0;
        foreach (var d in defaults.Where(d => !have.Contains(d.Code))) { db.Add(new Plan { Code = d.Code, Name = d.Name, MaxActiveEmployees = d.Cap, MonthlyPrice = d.Price, IsQuote = d.Quote, Currency = "EGP", BillingPeriod = "Annual", IsFinal = false }); n++; }
        if (n > 0) db.Add(new PlatformAuditLog { At = DateTime.UtcNow, Actor = "system", Action = "PlansSeeded", CompanyId = 0, TenantSlug = "", Reason = $"{n} default plan(s) added; prices are not final" });
        await db.SaveChangesAsync(); return n;
    }
    public async Task AssignAsync(int companyId, int? planId, string actor, string reason)
    {
        Guard(); reason = (reason ?? "").Trim(); if (reason.Length is < 3 or > 500) throw new DomainException("err.tenantReason");
        var t = await db.Set<Tenant>().FirstOrDefaultAsync(x => x.Id == companyId) ?? throw new DomainException("err.notFound");
        var plan = planId == null ? null : await db.Set<Plan>().FirstOrDefaultAsync(x => x.Id == planId && x.Active) ?? throw new DomainException("err.notFound");
        var row = await db.Set<CompanySubscription>().FirstOrDefaultAsync(x => x.CompanyId == companyId);
        if (plan == null) { if (row != null) db.Remove(row); }
        else if (row == null) db.Add(new CompanySubscription { CompanyId = companyId, PlanId = plan.Id, Since = DateTime.UtcNow, AssignedBy = Who(actor) });
        else { row.PlanId = plan.Id; row.Since = DateTime.UtcNow; row.AssignedBy = Who(actor); }
        db.Add(new PlatformAuditLog { At = DateTime.UtcNow, Actor = Who(actor), Action = plan == null ? "PlanRemoved" : "PlanAssigned", CompanyId = companyId, TenantSlug = t.Slug, Reason = (plan == null ? "" : plan.Code + ": ") + reason });
        await db.SaveChangesAsync();
    }
    /// <summary>Records active employees of every Active company for the month. Existing records are never changed, so running it twice is safe. Returns the number written.</summary>
    public async Task<int> RecordUsageAsync(int year, int month) { Guard(); return await RecordCoreAsync(year, month); }

    /// <summary>US-SUB-004 automatic capture for the internal scheduler (no staff sign-in exists there, so no platform guard; it is not reachable from any request). The first run of each month records that month for every Active company; later runs and manual records are never overwritten.</summary>
    public Task<int> RecordCurrentMonthAsync(DateTime today) => RecordCoreAsync(today.Year, today.Month);

    async Task<int> RecordCoreAsync(int year, int month)
    {
        if (year is < 2000 or > 2100 || month is < 1 or > 12) throw new DomainException("err.required");
        var tenants = await db.Set<Tenant>().AsNoTracking().Where(t => t.Status == "Active").ToListAsync();
        var counts = (await db.Set<Employee>().IgnoreQueryFilters().AsNoTracking().Select(e => new { T = EF.Property<int>(e, "TenantId"), e.Status }).ToListAsync())
            .Where(x => x.Status is EmployeeStatus.Active or EmployeeStatus.OnLeave).GroupBy(x => x.T).ToDictionary(g => g.Key, g => g.Count());
        var have = (await db.Set<UsageRecord>().Where(u => u.Year == year && u.Month == month).Select(u => u.CompanyId).ToListAsync()).ToHashSet();
        var n = 0;
        foreach (var t in tenants.Where(t => !have.Contains(t.Id))) { db.Add(new UsageRecord { CompanyId = t.Id, Year = year, Month = month, ActiveEmployees = counts.GetValueOrDefault(t.Id), RecordedAt = DateTime.UtcNow }); n++; }
        await db.SaveChangesAsync(); return n;
    }
    public async Task<List<UsageRecord>> UsageAsync(int take = 60) { Guard(); return await db.Set<UsageRecord>().AsNoTracking().OrderByDescending(u => u.Year).ThenByDescending(u => u.Month).ThenBy(u => u.CompanyId).Take(take).ToListAsync(); }
    /// <summary>US-SUB-006 free part. Records that a bank transfer was received from a company. Not an invoice, no payment provider, no effect on plans or access.</summary>
    public async Task RecordTransferAsync(int companyId, decimal amount, string reference, DateTime receivedOn, string actor)
    {
        Guard(); reference = (reference ?? "").Trim();
        if (amount is <= 0 or > 100000000 || decimal.Round(amount, 2) != amount || reference.Length is 0 or > 100 || receivedOn.Year is < 2000 or > 2100) throw new DomainException("err.required");
        var t = await db.Set<Tenant>().FirstOrDefaultAsync(x => x.Id == companyId) ?? throw new DomainException("err.notFound");
        db.Add(new BankTransferRecord { CompanyId = companyId, Amount = amount, Reference = reference, ReceivedOn = receivedOn.Date, RecordedBy = Who(actor), RecordedAt = DateTime.UtcNow });
        db.Add(new PlatformAuditLog { At = DateTime.UtcNow, Actor = Who(actor), Action = "TransferRecorded", CompanyId = companyId, TenantSlug = t.Slug, Reason = $"{amount} EGP received {receivedOn:yyyy-MM-dd}, ref {reference}" });
        await db.SaveChangesAsync();
    }
    public async Task<List<BankTransferRecord>> TransfersAsync(int take = 60) { Guard(); return await db.Set<BankTransferRecord>().AsNoTracking().OrderByDescending(x => x.ReceivedOn).ThenByDescending(x => x.Id).Take(take).ToListAsync(); }
    static string Who(string? a) => string.IsNullOrWhiteSpace(a) ? "unknown" : a.Trim();
}
