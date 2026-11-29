using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PeopleHub.Application.Common.Tenancy;
using PeopleHub.Domain.Entities;
using PeopleHub.Infrastructure.Persistence;
using PeopleHub.Web.Services;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>Background jobs run once per active company, each with that company as the ambient tenant (ADR-0023).</summary>
public class TenantJobsTests
{
    [Fact] public async Task EveryTenantIsTriedAndFailuresAreRaisedAfterwards()
    {
        var ran = new List<int>();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => TenantJobs.ForEachAsync([1, 2, 3], id => { ran.Add(id); if (id == 2) throw new InvalidOperationException("boom"); return Task.CompletedTask; }));
        Assert.Equal([1, 2, 3], ran); Assert.Equal("boom", ex.Message);
        var many = await Assert.ThrowsAsync<AggregateException>(() => TenantJobs.ForEachAsync([1, 2], _ => throw new InvalidOperationException("x")));
        Assert.Equal(2, many.InnerExceptions.Count);
    }
    [Fact] public async Task ShutdownCancellationIsNotSwallowed() =>
        await Assert.ThrowsAsync<OperationCanceledException>(() => TenantJobs.ForEachAsync([1, 2], _ => throw new OperationCanceledException()));

    [Fact] public async Task PerTenantRunsOncePerActiveCompanyWithThatCompanyAsAmbientTenant()
    {
        await using var keep = new SqliteConnection("Data Source=:memory:"); await keep.OpenAsync();
        var services = new ServiceCollection();
        services.AddScoped<MutableTenantContext>(_ => new MutableTenantContext());
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<MutableTenantContext>());
        services.AddScoped<ITenantOverride>(sp => sp.GetRequiredService<MutableTenantContext>());
        services.AddDbContext<AppDbContext>(o => o.UseSqlite(keep));
        await using var root = services.BuildServiceProvider();
        using (var s = root.CreateScope())
        {
            var db = s.ServiceProvider.GetRequiredService<AppDbContext>(); await db.Database.EnsureCreatedAsync();
            db.Set<Tenant>().Add(new Tenant { Id = 2, Name = "ZZ B (fictional)", Slug = "zz-b", Status = "Active" });
            db.Set<Tenant>().Add(new Tenant { Id = 3, Name = "ZZ C suspended (fictional)", Slug = "zz-c", Status = "Suspended" });
            await db.SaveChangesAsync();
        }
        var seen = new List<int>();
        await TenantJobs.PerTenant(root.GetRequiredService<IServiceScopeFactory>(), sp => { seen.Add(sp.GetRequiredService<ITenantContext>().TenantId); return Task.CompletedTask; })(root);
        Assert.Equal([1, 2], seen); // active companies only, suspended company 3 is skipped
    }
}
