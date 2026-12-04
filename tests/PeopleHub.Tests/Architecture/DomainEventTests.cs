using Microsoft.EntityFrameworkCore;
using PeopleHub.Application.Common.Events;
using PeopleHub.Domain.Entities;
using PeopleHub.Infrastructure.Persistence;
using Xunit;
namespace PeopleHub.Tests.Architecture;

public class DomainEventTests
{
    sealed class Capture : IDomainEventDispatcher
    {
        public List<IDomainEvent> Seen = new();
        public Task DispatchAsync(IReadOnlyCollection<IDomainEvent> e, CancellationToken ct = default) { Seen.AddRange(e); return Task.CompletedTask; }
    }
    static async Task<(AppDbContext db, Capture cap)> Make()
    {
        var cap = new Capture();
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options, null, cap);
        await db.Database.OpenConnectionAsync(); await db.Database.MigrateAsync();
        await PeopleHub.Infrastructure.Persistence.SeedData.InitializeAsync(db, "Admin123!", "Demo123!", new DateTime(2026, 11, 24));
        cap.Seen.Clear(); return (db, cap);
    }
    [Fact] public async Task StatusChangeRaisesEventAfterSaveOnly()
    {
        var (db, cap) = await Make();
        var emp = await db.Set<Employee>().FirstAsync();
        var from = emp.Status; var to = from == EmployeeStatus.Suspended ? EmployeeStatus.Active : EmployeeStatus.Suspended;
        emp.Status = to; Assert.Empty(cap.Seen);
        await db.SaveChangesAsync();
        var ev = Assert.IsType<EmployeeStatusChanged>(Assert.Single(cap.Seen.OfType<EmployeeStatusChanged>()));
        Assert.Equal((emp.Id, from, to, 1), (ev.EmployeeId, ev.From, ev.To, ev.TenantId));
        // US-D2-005: the same save also raises the LedgerHub master-sync upsert, after the save only
        Assert.Equal(emp.Id, Assert.IsType<EmployeeLedgerUpserted>(Assert.Single(cap.Seen.OfType<EmployeeLedgerUpserted>())).EmployeeId);
    }
    [Fact] public async Task UnrelatedChangeRaisesOnlyTheLedgerUpsert()
    {
        var (db, cap) = await Make();
        var emp = await db.Set<Employee>().FirstAsync(); emp.MaritalStatus = emp.MaritalStatus + "x"; await db.SaveChangesAsync();
        // US-D2-005: any employee save syncs the master record to LedgerHub; no status event for an unrelated change
        Assert.Equal(emp.Id, Assert.IsType<EmployeeLedgerUpserted>(Assert.Single(cap.Seen)).EmployeeId);
    }
}
