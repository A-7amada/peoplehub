using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PeopleHub.Application.Common.Tenancy;
using PeopleHub.Application.Modules.Platform;
using PeopleHub.Domain.Entities;
using PeopleHub.Infrastructure.Persistence;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>ADR-0023 stage 6 slice: plan catalogue, assignment, active-employee limit and monthly usage record (US-SUB-001/002/004).</summary>
public class SubscriptionPlanTests
{
    sealed class Rig : IAsyncDisposable
    {
        public SqliteConnection C = new("Data Source=:memory:"); public MutableTenantContext Ctx = new(); public AppDbContext Db = null!;
        public async Task<Rig> Init() { await C.OpenAsync(); Db = new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(C).Options, Ctx); await Db.Database.EnsureCreatedAsync(); await SeedData.SeedAccessAndWorkflowsAsync(Db); return this; }
        public SubscriptionAdminService Subs(bool platform = true) => new(Db, new FixedTenantContext(TenantIds.Default, platform));
        public async Task<int> Company(string slug) => await new TenantAdminService(Db, new FixedTenantContext(TenantIds.Default, true), new TenantProvisioner(Db, Ctx)).CreateAsync("Co " + slug, slug, "a@" + slug + ".test", "Passw0rdX", "staff@platform.test", "test company");
        public async Task AddWorking(int tenant, int n)
        {
            Ctx.Override = tenant;
            var d = new Department { Name = "D" }; var b = new Branch { Name = "B" }; var j = new JobTitle { Name = "J" }; Db.AddRange(d, b, j); await Db.SaveChangesAsync();
            for (var i = 0; i < n; i++) Db.Add(new Employee { Code = "X" + i, FullName = "Fict " + i, DepartmentId = d.Id, BranchId = b.Id, JobTitleId = j.Id, Status = EmployeeStatus.Active, Email = $"x{i}@t.test" });
            await Db.SaveChangesAsync(); Ctx.Override = null;
        }
        public async ValueTask DisposeAsync() { await Db.DisposeAsync(); await C.DisposeAsync(); }
    }

    [Fact] public async Task OnlyPlatformStaffAndPlanInputIsValidated()
    {
        await using var r = await new Rig().Init();
        await Assert.ThrowsAsync<DomainException>(() => r.Subs(false).AddPlanAsync("S", "Small", 5, 0, "x"));
        await Assert.ThrowsAsync<DomainException>(() => r.Subs().AddPlanAsync("bad code!", "Small", 5, 0, "x"));
        await Assert.ThrowsAsync<DomainException>(() => r.Subs().AddPlanAsync("SM", "Small", -1, 0, "x"));
        await r.Subs().AddPlanAsync("sm", "Small", 2, 10.5m, "staff");
        Assert.Equal("SM", (await r.Subs().PlansAsync()).Single().Code);
        await Assert.ThrowsAsync<DomainException>(() => r.Subs().AddPlanAsync("SM", "Dup", 2, 0, "staff"));
    }

    [Fact] public async Task LimitBlocksOnlyNewEmployeesAndNoPlanOrZeroIsUnlimited()
    {
        await using var r = await new Rig().Init();
        var co = await r.Company("acme"); await r.AddWorking(co, 2);
        var tc = new FixedTenantContext(co); r.Ctx.Override = co; // the data context and the tenant context agree in production
        await Entitlements.EnsureCanAddEmployeeAsync(r.Db, tc);
        r.Ctx.Override = null; await r.Subs().AddPlanAsync("SM", "Small", 2, 0, "staff"); await r.Subs().AddPlanAsync("OPEN", "Open", 0, 0, "staff");
        var plans = await r.Subs().PlansAsync();
        await r.Subs().AssignAsync(co, plans.Single(p => p.Code == "SM").Id, "staff", "pilot");
        r.Ctx.Override = co;
        await Assert.ThrowsAsync<DomainException>(() => Entitlements.EnsureCanAddEmployeeAsync(r.Db, tc));
        await Entitlements.EnsureCanAddEmployeeAsync(r.Db, null);
        r.Ctx.Override = null; await r.Subs().AssignAsync(co, plans.Single(p => p.Code == "OPEN").Id, "staff", "upgrade");
        r.Ctx.Override = co; await Entitlements.EnsureCanAddEmployeeAsync(r.Db, tc);
        r.Ctx.Override = null; await r.Subs().AssignAsync(co, null, "staff", "remove plan");
        Assert.Empty(await r.Db.Set<CompanySubscription>().ToListAsync());
        Assert.Equal(new[] { "PlanAdded", "PlanAdded", "PlanAssigned", "PlanAssigned", "PlanRemoved" }, (await r.Db.Set<PlatformAuditLog>().Where(a => a.Action.StartsWith("Plan")).OrderBy(a => a.Id).ToListAsync()).Select(a => a.Action).ToArray());
    }

    [Fact] public async Task UsageIsRecordedOncePerCompanyAndMonthAndNeverChanged()
    {
        await using var r = await new Rig().Init();
        var co = await r.Company("beta"); await r.AddWorking(co, 3);
        Assert.Equal(2, await r.Subs().RecordUsageAsync(2031, 5));
        await r.AddWorking(co, 0);
        r.Ctx.Override = co; var dep = await r.Db.Set<Department>().FirstAsync(); var br = await r.Db.Set<Branch>().FirstAsync(); var jt = await r.Db.Set<JobTitle>().FirstAsync();
        r.Db.Add(new Employee { Code = "Z9", FullName = "Late", DepartmentId = dep.Id, BranchId = br.Id, JobTitleId = jt.Id, Status = EmployeeStatus.Active, Email = "z9@t.test" }); await r.Db.SaveChangesAsync(); r.Ctx.Override = null;
        Assert.Equal(0, await r.Subs().RecordUsageAsync(2031, 5));
        var rows = await r.Subs().UsageAsync();
        Assert.Equal(3, rows.Single(u => u.CompanyId == co).ActiveEmployees);
        Assert.Equal(1, await r.Subs().RecordUsageAsync(2031, 6) - 1);
        await Assert.ThrowsAsync<DomainException>(() => r.Subs().RecordUsageAsync(2031, 13));
        await Assert.ThrowsAsync<DomainException>(() => r.Subs(false).RecordUsageAsync(2031, 5));
    }

    [Fact] public async Task TransferRecordIsValidatedAuditedAndPlatformOnly()
    {
        await using var r = await new Rig().Init(); var co = await r.Company("gamma");
        await r.Subs().RecordTransferAsync(co, 1500.50m, "TRX-1", new DateTime(2031, 5, 3, 14, 0, 0), "staff");
        var row = (await r.Subs().TransfersAsync()).Single(); Assert.Equal(1500.50m, row.Amount); Assert.Equal(new DateTime(2031, 5, 3), row.ReceivedOn);
        await Assert.ThrowsAsync<DomainException>(() => r.Subs().RecordTransferAsync(co, 0, "x", new DateTime(2031, 5, 3), "staff"));
        await Assert.ThrowsAsync<DomainException>(() => r.Subs().RecordTransferAsync(co, 10.123m, "x", new DateTime(2031, 5, 3), "staff"));
        await Assert.ThrowsAsync<DomainException>(() => r.Subs().RecordTransferAsync(co, 10, "", new DateTime(2031, 5, 3), "staff"));
        await Assert.ThrowsAsync<DomainException>(() => r.Subs().RecordTransferAsync(9999, 10, "x", new DateTime(2031, 5, 3), "staff"));
        await Assert.ThrowsAsync<DomainException>(() => r.Subs(false).RecordTransferAsync(co, 10, "x", new DateTime(2031, 5, 3), "staff"));
        await Assert.ThrowsAsync<DomainException>(() => r.Subs(false).TransfersAsync());
        Assert.Single(await r.Db.Set<PlatformAuditLog>().Where(a => a.Action == "TransferRecorded").ToListAsync());
    }
}
