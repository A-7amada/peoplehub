using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PeopleHub.Application.Common.Tenancy;
using PeopleHub.Domain.Entities;
using PeopleHub.Infrastructure.Persistence;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>The database has no foreign keys, so ids that point at another company's rows are refused in the DbContext (ADR-0023).
/// Also: synchronous SaveChanges is refused (it would skip every guard) and every AutoInclude target is tenant filtered.</summary>
public class CrossTenantReferenceTests
{
    static AppDbContext Ctx(SqliteConnection c, int tenant) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(c).Options, new FixedTenantContext(tenant));
    static async Task<SqliteConnection> Shared() { var c = new SqliteConnection("Data Source=:memory:"); await c.OpenAsync(); await using var d = Ctx(c, 1); await d.Database.EnsureCreatedAsync(); return c; }
    static async Task<int> Dept(SqliteConnection c, int tenant, string name) { await using var d = Ctx(c, tenant); var x = new Department { Name = name, NameAr = name }; d.Add(x); await d.SaveChangesAsync(); return x.Id; }

    static async Task<(int job, int branch)> JobBranch(SqliteConnection c, int tenant)
    { await using var d = Ctx(c, tenant); var j = new JobTitle { Name = "J", NameAr = "J" }; var b = new Branch { Name = "B", NameAr = "B", City = "C" }; d.Add(j); d.Add(b); await d.SaveChangesAsync(); return (j.Id, b.Id); }
    [Fact] public async Task ARowCannotPointAtAnotherCompanysDepartment()
    {
        await using var c = await Shared();
        var foreign = await Dept(c, 2, "Company B finance"); var (job, br) = await JobBranch(c, 1);
        await using var a = Ctx(c, 1);
        Assert.Null(await a.Set<Department>().FirstOrDefaultAsync(x => x.Id == foreign));
        a.Add(new Employee { Code = "ZZ-X1", FullName = "ZZ Cross Ref", Email = "zz-x1@example.invalid", DepartmentId = foreign, JobTitleId = job, BranchId = br });
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => a.SaveChangesAsync());
        Assert.Contains("Cross-tenant reference", ex.Message);
    }
    [Fact] public async Task ChangingAReferenceToAnotherCompanysRowIsRefused()
    {
        await using var c = await Shared();
        var own = await Dept(c, 1, "Own"); var foreign = await Dept(c, 2, "Foreign"); var (job, br) = await JobBranch(c, 1);
        int empId; await using (var a = Ctx(c, 1)) { var e = new Employee { Code = "ZZ-X2", FullName = "ZZ Move", Email = "zz-x2@example.invalid", DepartmentId = own, JobTitleId = job, BranchId = br }; a.Add(e); await a.SaveChangesAsync(); empId = e.Id; }
        await using var b = Ctx(c, 1); var emp = await b.Set<Employee>().FirstAsync(x => x.Id == empId); emp.DepartmentId = foreign;
        await Assert.ThrowsAsync<InvalidOperationException>(() => b.SaveChangesAsync());
    }
    [Fact] public async Task OwnCompanyReferencesStillWork()
    {
        await using var c = await Shared();
        var own = await Dept(c, 1, "Own"); var (job, br) = await JobBranch(c, 1); await using var a = Ctx(c, 1);
        var e = new Employee { Code = "ZZ-X3", FullName = "ZZ Own", Email = "zz-x3@example.invalid", DepartmentId = own, JobTitleId = job, BranchId = br }; a.Add(e); await a.SaveChangesAsync();
        Assert.True(e.Id > 0);
        // the other company can use the same ids in its own data without seeing ours
        await using var b = Ctx(c, 2); Assert.Null(await b.Set<Employee>().FirstOrDefaultAsync(x => x.Id == e.Id));
    }
    [Fact] public async Task SynchronousSaveChangesIsRefused()
    {
        await using var c = await Shared(); await using var a = Ctx(c, 1);
        a.Add(new Branch { Name = "Sync" });
        Assert.Throws<InvalidOperationException>(() => a.SaveChanges());
        Assert.Throws<InvalidOperationException>(() => a.SaveChanges(true));
        await a.SaveChangesAsync(); // the async path still works
        await Task.CompletedTask;
    }
    [Fact] public async Task EveryAutoIncludeTargetIsTenantFiltered()
    {
        await using var c = await Shared(); await using var a = Ctx(c, 1);
        var bad = new List<string>();
        foreach (var t in a.Model.GetEntityTypes())
            foreach (var n in t.GetNavigations().Where(n => n.IsEagerLoaded))
                if (n.TargetEntityType.GetQueryFilter() == null) bad.Add($"{t.ClrType.Name}.{n.Name} -> {n.TargetEntityType.ClrType.Name}");
        Assert.True(bad.Count == 0, "AutoInclude target without a tenant filter: " + string.Join("; ", bad));
    }
}
