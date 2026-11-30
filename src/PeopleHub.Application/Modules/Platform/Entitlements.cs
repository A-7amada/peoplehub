using PeopleHub.Application.Common;
using PeopleHub.Application.Common.Tenancy;
using PeopleHub.Domain.Entities;
using PeopleHub.Domain.Interfaces;
namespace PeopleHub.Application.Modules.Platform;
/// <summary>US-SUB-002 plan limit on active employees. A company with no plan, an inactive plan row or a limit of 0 is unlimited. Only adding a new employee is blocked: existing people and every other feature keep working. Illustrative.</summary>
public static class Entitlements
{
    public static async Task EnsureCanAddEmployeeAsync(IRepository repo, ITenantContext? tenant, AppClock? clock = null)
    {
        if (tenant == null || tenant.IsPlatform) return;
        var sub = await repo.FirstOrDefaultAsync(repo.Query<CompanySubscription>().Where(x => x.CompanyId == tenant.TenantId));
        if (sub == null) return;
        var plan = await repo.FirstOrDefaultAsync(repo.Query<Plan>().Where(x => x.Id == sub.PlanId));
        if (plan == null || plan.MaxActiveEmployees <= 0) return;
        var working = (await repo.ToListAsync(repo.Query<Employee>())).Count(e => e.IsWorking);
        var today = (clock?.Today ?? DateTime.UtcNow.Date).Date;
        if (working < plan.MaxActiveEmployees) { if (sub.OverCapSince != null) sub.OverCapSince = null; return; }
        // At or above the cap: grace lets new employees in up to GracePercent above the cap, for at most GraceDays from the first over-cap day.
        var graceLimit = plan.MaxActiveEmployees + (int)Math.Ceiling(plan.MaxActiveEmployees * plan.GracePercent / 100m);
        var started = sub.OverCapSince ?? today;
        if (plan.GracePercent <= 0 || plan.GraceDays <= 0 || working >= graceLimit || (today - started.Date).Days > plan.GraceDays) throw new DomainException("err.planLimit");
        sub.OverCapSince ??= today;
    }
}

/// <summary>US-SUB-010: what a company may see of its own plan and monthly usage. Reads only rows whose CompanyId is the caller's tenant, so another company's usage or plan can never be returned. No prices and no invoices are shown (none exist).</summary>
public static class CompanyBillingView
{
    public record Usage(int Year, int Month, int ActiveEmployees);
    public record View(string? PlanName, int MaxActiveEmployees, int ActiveNow, List<Usage> History, SubscriptionState State = SubscriptionState.Active, int GracePercent = 0, int GraceDays = 0)
    {
        /// <summary>NEW-07 AC5: the cap only blocks NEW employees; people already employed are never removed. Over the cap means at or above a limit that is greater than 0.</summary>
        public bool AtOrOverCap => MaxActiveEmployees > 0 && ActiveNow >= MaxActiveEmployees;
        public bool OverCap => MaxActiveEmployees > 0 && ActiveNow > MaxActiveEmployees;
        public int GraceLimit => MaxActiveEmployees + (int)Math.Ceiling(MaxActiveEmployees * GracePercent / 100m);
    }
    public static async Task<View> GetAsync(IRepository repo, ITenantContext tenant, ICurrentUser me)
    {
        if (tenant.IsPlatform || !me.Can(Perm.AdmSettings)) throw new DomainException("err.forbidden");
        var sub = await repo.FirstOrDefaultAsync(repo.Query<CompanySubscription>().Where(x => x.CompanyId == tenant.TenantId));
        var plan = sub == null ? null : await repo.FirstOrDefaultAsync(repo.Query<Plan>().Where(x => x.Id == sub.PlanId));
        var now = (await repo.ToListAsync(repo.Query<Employee>())).Count(e => e.IsWorking);
        var hist = (await repo.ToListAsync(repo.Query<UsageRecord>().Where(u => u.CompanyId == tenant.TenantId).OrderByDescending(u => u.Year).ThenByDescending(u => u.Month))).Take(24).Select(u => new Usage(u.Year, u.Month, u.ActiveEmployees)).ToList();
        return new(plan?.Name, plan?.MaxActiveEmployees ?? 0, now, hist, sub == null ? SubscriptionState.Active : SubscriptionRules.StateFor(DateTime.UtcNow.Date, sub.Since, sub.IsPaid, sub.PastDueSince), plan?.GracePercent ?? 0, plan?.GraceDays ?? 0);
    }
}
