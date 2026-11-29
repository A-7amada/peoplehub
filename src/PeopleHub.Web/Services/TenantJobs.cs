using Microsoft.EntityFrameworkCore;
using PeopleHub.Application.Common.Tenancy;
using PeopleHub.Domain.Entities;
using PeopleHub.Infrastructure.Persistence;
namespace PeopleHub.Web.Services;

/// <summary>Per-tenant context for background jobs (ADR-0001, ADR-0003, ADR-0023). Without it a background scope has no request, so
/// every job silently ran for the default company only. A job wrapped here runs once per active company, each in its own scope with
/// that company as the ambient tenant, so the query filters and tenant guards apply exactly as for a web request. One company failing
/// does not stop the others; the failures are raised together after every company has been tried.</summary>
public static class TenantJobs
{
    public static async Task ForEachAsync(IEnumerable<int> tenantIds, Func<int, Task> run)
    {
        var errors = new List<Exception>();
        foreach (var id in tenantIds)
        {
            try { await run(id); }
            catch (Exception ex) when (ex is not OperationCanceledException) { errors.Add(new InvalidOperationException($"Tenant {id}: {ex.GetType().Name}", ex)); }
        }
        if (errors.Count == 1) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(errors[0].InnerException!).Throw();
        if (errors.Count > 1) throw new AggregateException(errors);
    }
    public static async Task<List<int>> ActiveTenantIdsAsync(IServiceScopeFactory scopes)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Set<Tenant>().AsNoTracking().Where(t => t.Status == "Active").OrderBy(t => t.Id).Select(t => t.Id).ToListAsync();
    }
    /// <summary>Wraps a job so it runs once per active company. Use inside JobTracker.Track so the lease and run record stay global.</summary>
    public static Func<IServiceProvider, Task> PerTenant(IServiceScopeFactory scopes, Func<IServiceProvider, Task> run) =>
        async _ => await ForEachAsync(await ActiveTenantIdsAsync(scopes), async id =>
        {
            using var scope = scopes.CreateScope();
            scope.ServiceProvider.GetRequiredService<ITenantOverride>().Override = id;
            await run(scope.ServiceProvider);
        });
}
