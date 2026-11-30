using Microsoft.EntityFrameworkCore;
using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Leave;
using PeopleHub.Application.Modules.Organization;
using PeopleHub.Application.Modules.Requests;
using PeopleHub.Domain.Entities;
using PeopleHub.Infrastructure.Persistence;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>NEW-05 year-rollover run (TC-NEW-05-1 to 6): preview, cap, idempotent rerun, report. Illustrative, not legally validated.</summary>
public class LeaveRolloverTests
{
 class User(bool grant = true) : ICurrentUser { public string Email => "hr1@example.local"; public int? EmployeeId => 1; public int UserId => 1; public bool IsAuthenticated => true; public bool IsInRole(string r) => false; public bool Can(string p) => grant; }
 static async Task<AppDbContext> Db() { var d = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options); await d.Database.OpenConnectionAsync(); await d.Database.MigrateAsync(); await SeedData.InitializeAsync(d, "Admin123!", "Demo123!", new DateTime(2026, 11, 24)); return d; }
 static LeaveRollover R(AppDbContext d, bool grant = true) { var u = new User(grant); var c = new AppClock(TimeProvider.System); var a = new AuditService(d, u, c); var l = new LeaveService(d, new AccessScope(d, u), u, a, new NotificationService(d, u, c), c, new WorkflowService(d, u, a)); return new(d, u, l, a); }
 // a far-future target year so seeded data never has the balance already
 const int Y = 2041;
 static async Task Seed(AppDbContext d)
 {
  var e = await d.Set<Employee>().Where(x => x.Status == EmployeeStatus.Active).OrderBy(x => x.Id).FirstAsync();
  var t = await d.Set<LeaveType>().Where(x => x.DeductsBalance).OrderBy(x => x.Id).FirstAsync(); t.MaxCarryOver = 5; t.DefaultDays = 21;
  d.Set<LeaveBalance>().RemoveRange(d.Set<LeaveBalance>().Where(b => b.Year >= Y - 1));
  d.Add(new LeaveBalance { EmployeeId = e.Id, LeaveTypeId = t.Id, Year = Y - 1, Entitled = 21, CarriedOver = 0, Used = 10 }); // remaining 11
  await d.SaveChangesAsync();
 }

 [Fact] public async Task TC_NEW_05_1_3_PreviewShowsTheCapAndRunMatchesIt()
 {
  await using var d = await Db(); await Seed(d);
  var prev = (await R(d).PreviewAsync(Y)).Where(r => r.PreviousRemaining == 11).ToList();
  Assert.Single(prev); Assert.Equal(5, prev[0].CarriedOver); Assert.Equal(6, prev[0].Forfeited);
  Assert.Equal(0, await d.Set<LeaveBalance>().CountAsync(b => b.Year == Y));
  var ran = (await R(d).RunAsync(Y)).Where(r => r.PreviousRemaining == 11).ToList();
  Assert.Equal(prev, ran);
  var nb = await d.Set<LeaveBalance>().SingleAsync(b => b.Year == Y && b.EmployeeId == prev[0].EmployeeId && b.LeaveTypeId == (d.Set<LeaveType>().Where(x => x.Code == prev[0].Type).Select(x => x.Id).First()));
  Assert.Equal(5, nb.CarriedOver);
  Assert.True(await d.Set<LeaveTransaction>().AnyAsync(x => x.Year == Y && x.Kind == "Opening"));
 }

 [Fact] public async Task TC_NEW_05_2_RerunChangesNothing()
 {
  await using var d = await Db(); await Seed(d);
  await R(d).RunAsync(Y);
  var balances = await d.Set<LeaveBalance>().CountAsync(b => b.Year == Y); var ledger = await d.Set<LeaveTransaction>().CountAsync(x => x.Year == Y);
  Assert.Empty(await R(d).RunAsync(Y));
  Assert.Equal(balances, await d.Set<LeaveBalance>().CountAsync(b => b.Year == Y)); Assert.Equal(ledger, await d.Set<LeaveTransaction>().CountAsync(x => x.Year == Y));
 }

 [Fact] public async Task TC_NEW_05_5_ReportIsCsvAndAudited()
 {
  await using var d = await Db(); await Seed(d);
  var rows = await R(d).RunAsync(Y); var csv = LeaveRollover.Csv(rows);
  Assert.StartsWith("EmployeeId,Employee,LeaveType,PreviousRemaining,CarriedOver,Forfeited", csv);
  Assert.Equal(rows.Count + 1, csv.TrimEnd('\n').Split('\n').Length);
  Assert.True(await d.Set<AuditLog>().AnyAsync(a => a.Action == "LeaveRolloverRun"));
 }

 [Fact] public async Task TC_NEW_05_7_NeedsLeaveAdminAndRejectsBadYears()
 {
  await using var d = await Db();
  await Assert.ThrowsAsync<DomainException>(() => R(d, false).PreviewAsync(Y));
  await Assert.ThrowsAsync<DomainException>(() => R(d).PreviewAsync(1999));
 }
}
