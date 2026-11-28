using PeopleHub.Application.Common.Tenancy;
using PeopleHub.Domain.Entities;
using PeopleHub.Domain.Interfaces;
namespace PeopleHub.Application.Modules.Platform;
/// <summary>US-SUB-002 plan limit on active employees. A company with no plan, an inactive plan row or a limit of 0 is unlimited. Only adding a new employee is blocked: existing people and every other feature keep working. Illustrative.</summary>
public static class Entitlements
{
    public static async Task EnsureCanAddEmployeeAsync(IRepository repo, ITenantContext? tenant)
    {
        if (tenant == null || tenant.IsPlatform) return;
        var sub = await repo.FirstOrDefaultAsync(repo.Query<CompanySubscription>().Where(x => x.CompanyId == tenant.TenantId));
        if (sub == null) return;
        var plan = await repo.FirstOrDefaultAsync(repo.Query<Plan>().Where(x => x.Id == sub.PlanId));
        if (plan == null || plan.MaxActiveEmployees <= 0) return;
        var working = (await repo.ToListAsync(repo.Query<Employee>())).Count(e => e.IsWorking);
        if (working >= plan.MaxActiveEmployees) throw new DomainException("err.planLimit");
    }
}
