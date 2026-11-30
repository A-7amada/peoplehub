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
    // ---- US-SUB-003/007/008/009 lifecycle. Dates in, no clock: tests pass the day. Nothing here deletes data. Illustrative, not final.
    static string Sys(string? a) => string.IsNullOrWhiteSpace(a) ? "system" : a.Trim();
    async Task<(CompanySubscription Sub, Tenant T)> SubOf(int companyId)
    {
        var t = await db.Set<Tenant>().FirstOrDefaultAsync(x => x.Id == companyId) ?? throw new DomainException("err.notFound");
        var s = await db.Set<CompanySubscription>().FirstOrDefaultAsync(x => x.CompanyId == companyId) ?? throw new DomainException("err.notFound");
        return (s, t);
    }
    void AuditOf(string actor, string action, Tenant t, string reason) => db.Add(new PlatformAuditLog { At = DateTime.UtcNow, Actor = Sys(actor), Action = action, CompanyId = t.Id, TenantSlug = t.Slug, Reason = reason });
    static string Need(string? reason) { reason = (reason ?? "").Trim(); if (reason.Length is < 3 or > 500) throw new DomainException("err.tenantReason"); return reason; }
    public async Task<int> ActiveCountAsync(int companyId) { Guard(); return (await db.Set<Employee>().IgnoreQueryFilters().Where(e => EF.Property<int>(e, "TenantId") == companyId).ToListAsync()).Count(e => e.IsWorking); }
    public async Task<Dictionary<int, (SubscriptionState State, bool Hold, int? Pending)>> StatesAsync(DateTime today)
    { Guard(); return (await db.Set<CompanySubscription>().AsNoTracking().ToListAsync()).ToDictionary(s => s.CompanyId, s => (SubscriptionRules.StateFor(today, s.Since, s.IsPaid, s.PastDueSince), s.LegalHold, s.PendingPlanId)); }
    public async Task<SubscriptionState> StateAsync(int companyId, DateTime today)
    {
        var s = await db.Set<CompanySubscription>().AsNoTracking().FirstOrDefaultAsync(x => x.CompanyId == companyId);
        return s == null ? SubscriptionState.Active : SubscriptionRules.StateFor(today, s.Since, s.IsPaid, s.PastDueSince);
    }
    public async Task RecordPaymentAsync(int companyId, string actor, string reason, DateTime today)
    {
        Guard(); reason = Need(reason); var (s, t) = await SubOf(companyId);
        s.IsPaid = true; s.PastDueSince = null; s.SuspendedOn = null;
        AuditOf(actor, "PaymentRecorded", t, "Payment recorded, company is Active again: " + reason); await db.SaveChangesAsync();
    }
    public async Task MarkPastDueAsync(int companyId, string actor, string reason, DateTime today)
    {
        Guard(); reason = Need(reason); var (s, t) = await SubOf(companyId);
        s.PastDueSince ??= today.Date; AuditOf(actor, "MarkedPastDue", t, $"Past due since {s.PastDueSince:yyyy-MM-dd}: " + reason); await db.SaveChangesAsync();
    }
    public async Task SetLegalHoldAsync(int companyId, bool on, string actor, string reason)
    {
        Guard(); reason = Need(reason); var (s, t) = await SubOf(companyId);
        s.LegalHold = on; s.LegalHoldReason = on ? reason : null; AuditOf(actor, on ? "LegalHoldOn" : "LegalHoldOff", t, reason); await db.SaveChangesAsync();
    }
    /// <summary>Overrides the plan cap for one company by moving it to another plan is not done here. Cap override = audited switch of the plan with a reason (see AssignAsync).</summary>
    public record ChangePreview(bool IsUpgrade, bool Fits, decimal ExtraNow, bool ScheduledAtRenewal);
    public async Task<ChangePreview> PreviewChangeAsync(int companyId, int newPlanId, int activeEmployees, int daysRemainingInMonth)
    {
        Guard(); var (s, _) = await SubOf(companyId);
        var oldP = await db.Set<Plan>().AsNoTracking().FirstAsync(x => x.Id == s.PlanId); var newP = await db.Set<Plan>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == newPlanId) ?? throw new DomainException("err.notFound");
        var up = newP.IsQuote || newP.MonthlyPrice > oldP.MonthlyPrice;
        var fits = SubscriptionRules.DowngradeFits(activeEmployees, newP.MaxActiveEmployees);
        return new(up, fits, up ? SubscriptionRules.UpgradeProration(oldP.MonthlyPrice, newP.MonthlyPrice, daysRemainingInMonth) : 0m, !up);
    }
    public async Task ChangePlanAsync(int companyId, int newPlanId, int activeEmployees, string actor, string reason)
    {
        Guard(); reason = Need(reason); var (s, t) = await SubOf(companyId);
        var p = await PreviewChangeAsync(companyId, newPlanId, activeEmployees, SubscriptionRules.DaysInBillingMonth);
        if (!p.Fits) throw new DomainException("err.planLimit");
        if (p.IsUpgrade) { s.PlanId = newPlanId; s.PendingPlanId = null; AuditOf(actor, "PlanUpgraded", t, $"Upgrade applied now: {reason}"); }
        else { s.PendingPlanId = newPlanId == s.PlanId ? null : newPlanId; AuditOf(actor, "PlanDowngradeScheduled", t, $"Downgrade scheduled at renewal, no refund (credit only): {reason}"); }
        await db.SaveChangesAsync();
    }
    /// <summary>Run by the internal scheduler (system actor). Moves companies into Suspended when due, records the day, and writes one reminder audit row on past-due days 0, 7 and 13. Returns the number of changes.</summary>
    public async Task<int> EvaluateAllAsync(DateTime today)
    {
        var n = 0;
        foreach (var s in await db.Set<CompanySubscription>().ToListAsync())
        {
            var t = await db.Set<Tenant>().FirstOrDefaultAsync(x => x.Id == s.CompanyId); if (t == null) continue;
            var st = SubscriptionRules.StateFor(today, s.Since, s.IsPaid, s.PastDueSince);
            if (st == SubscriptionState.Suspended && s.SuspendedOn == null) { s.SuspendedOn = today.Date; AuditOf("system", "LifecycleSuspended", t, "Past due beyond the read-only window: suspended by the scheduler"); n++; }
            if (s.PastDueSince is { } p && SubscriptionRules.ReminderDue(today, p) && !await db.Set<PlatformAuditLog>().AnyAsync(a => a.CompanyId == t.Id && a.Action == "PastDueReminder" && a.Reason.StartsWith("Day " + (today.Date - p.Date).Days + " ")))
            { AuditOf("system", "PastDueReminder", t, $"Day {(today.Date - p.Date).Days} reminder: payment is overdue"); n++; }
        }
        if (n > 0) await db.SaveChangesAsync(); return n;
    }
    /// <summary>US-SUB-009 dry-run: LISTS companies due for deletion or anonymisation. Never deletes.</summary>
    public async Task<List<(int CompanyId, DateTime SuspendedOn)>> DeletionDueListAsync(DateTime today)
    {
        Guard(); var rows = await db.Set<CompanySubscription>().AsNoTracking().Where(x => x.SuspendedOn != null).ToListAsync();
        return rows.Where(x => SubscriptionRules.DueForDeletion(today, x.SuspendedOn!.Value, x.LegalHold)).Select(x => (x.CompanyId, x.SuspendedOn!.Value)).ToList();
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
