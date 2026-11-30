using Microsoft.EntityFrameworkCore;
using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Leave;
using PeopleHub.Domain.Entities;
using PeopleHub.Infrastructure.Persistence;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>US-PH2-004 part 2 remainder (TC-PH2-004b-3, 4, 6 to 10): Basis setting and the HR then Finance approval for end-of-service requests. Illustrative, not legally validated.</summary>
public class LeaveEncashmentBasisTests
{
 class User(string email, params string[] perms) : ICurrentUser { public string Email => email; public int? EmployeeId => 1; public int UserId => 1; public bool IsAuthenticated => true; public bool IsInRole(string r) => false; public bool Can(string p) => perms.Contains(p); }
 class Time : TimeProvider { public override DateTimeOffset GetUtcNow() => new(2026, 11, 24, 18, 0, 0, TimeSpan.Zero); }
 static async Task<AppDbContext> Db() { var d = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options); await d.Database.OpenConnectionAsync(); await d.Database.MigrateAsync(); await SeedData.InitializeAsync(d, "Admin123!", "Demo123!", new DateTime(2026, 11, 24)); return d; }
 static LeaveEncashments S(AppDbContext d, string email, params string[] perms) { var u = new User(email, perms); var c = new AppClock(new Time()); return new(d, u, new AuditService(d, u, c), c); }
 static LeaveEncashments Hr(AppDbContext d, string email = "hr1@example.local") => S(d, email, Perm.LeaveAdmin);
 static LeaveEncashments Fin(AppDbContext d, string email = "fin@example.local") => S(d, email, Perm.LeaveAdmin, Perm.PayFinance);
 static LeaveEncashments Set(AppDbContext d) => S(d, "owner@example.local", Perm.AdmSettings, Perm.LeaveAdmin);
 static async Task<(int Emp, int Type, int Year, decimal Remaining)> Bal(AppDbContext d) { var b = await d.Set<LeaveBalance>().Where(x => x.Entitled + x.CarriedOver - x.Used >= 5).OrderBy(x => x.Id).FirstAsync(); return (b.EmployeeId, b.LeaveTypeId, b.Year, b.Remaining); }
 static async Task Leave(AppDbContext d, int emp) { var e = await d.Set<Employee>().SingleAsync(x => x.Id == emp); e.Status = EmployeeStatus.Resigned; await d.SaveChangesAsync(); }
 static async Task<decimal> Remaining(AppDbContext d, int e, int t, int y) => (await d.Set<LeaveBalance>().SingleAsync(x => x.EmployeeId == e && x.LeaveTypeId == t && x.Year == y)).Remaining;

 [Fact] public async Task TC_PH2_004b_3_9_DefaultAllowsInServiceAndBasisChangeNeedsAccessAndIsAudited()
 {
  await using var d = await Db(); var (e, t, y, _) = await Bal(d);
  Assert.Equal(LeaveEncashments.BasisBoth, await Hr(d).BasisAsync());
  await Hr(d).SetMaxDaysAsync(t, 5); await Hr(d).RequestAsync(e, t, y, 1);
  await Assert.ThrowsAsync<DomainException>(() => Hr(d).SetBasisAsync(LeaveEncashments.BasisEosOnly));
  await Assert.ThrowsAsync<DomainException>(() => Set(d).SetBasisAsync("Nonsense"));
  await Set(d).SetBasisAsync(LeaveEncashments.BasisEosOnly);
  Assert.Equal(LeaveEncashments.BasisEosOnly, await Hr(d).BasisAsync());
  Assert.True(await d.Set<AuditLog>().AnyAsync(a => a.Action == "LeaveEncashBasis"));
 }

 [Fact] public async Task TC_PH2_004b_4_EndOfServiceOnlyRefusesAnInServiceRequest()
 {
  await using var d = await Db(); var (e, t, y, _) = await Bal(d);
  await Hr(d).SetMaxDaysAsync(t, 5); await Set(d).SetBasisAsync(LeaveEncashments.BasisEosOnly);
  await Assert.ThrowsAsync<DomainException>(() => Hr(d).RequestAsync(e, t, y, 1));
  await Leave(d, e); await Hr(d).RequestAsync(e, t, y, 1);
  Assert.Equal(1, await d.Set<LeaveEncashment>().CountAsync());
 }

 [Fact] public async Task TC_PH2_004b_6_7_8_LeaverNeedsHrThenADifferentFinanceApproval()
 {
  await using var d = await Db(); var (e, t, y, rem) = await Bal(d);
  await Hr(d).SetMaxDaysAsync(t, 5); await Leave(d, e); await Hr(d).RequestAsync(e, t, y, 2);
  var r = await d.Set<LeaveEncashment>().SingleAsync();
  await Assert.ThrowsAsync<DomainException>(() => Fin(d, "hr1@example.local").DecideAsync(r.Id, true, "requester"));
  await Hr(d, "hr2@example.local").DecideAsync(r.Id, true, "hr ok");
  Assert.Equal("HrApproved", (await d.Set<LeaveEncashment>().SingleAsync()).Status);
  Assert.Equal(rem, await Remaining(d, e, t, y));
  await Assert.ThrowsAsync<DomainException>(() => Hr(d, "hr3@example.local").DecideAsync(r.Id, true, "no finance access"));
  await Assert.ThrowsAsync<DomainException>(() => Fin(d, "hr2@example.local").DecideAsync(r.Id, true, "same person"));
  await Fin(d).DecideAsync(r.Id, true, "fin ok");
  var done = await d.Set<LeaveEncashment>().SingleAsync();
  Assert.Equal("Approved", done.Status); Assert.Contains("HR: hr ok", done.DecisionNote); Assert.Contains("Finance: fin ok", done.DecisionNote);
  Assert.Equal(rem - 2, await Remaining(d, e, t, y));
  Assert.True(await d.Set<AuditLog>().AnyAsync(a => a.Action == "LeaveEncashHrApproved"));
 }

 [Fact] public async Task TC_PH2_004b_10_InServiceStaysSingleStep()
 {
  await using var d = await Db(); var (e, t, y, rem) = await Bal(d);
  await Hr(d).SetMaxDaysAsync(t, 5); await Hr(d).RequestAsync(e, t, y, 2);
  var r = await d.Set<LeaveEncashment>().SingleAsync();
  await Hr(d, "hr2@example.local").DecideAsync(r.Id, true, "ok");
  Assert.Equal("Approved", (await d.Set<LeaveEncashment>().SingleAsync()).Status);
  Assert.Equal(rem - 2, await Remaining(d, e, t, y));
 }

 [Fact] public async Task RejectAndCancelStillWorkAfterTheHrStep()
 {
  await using var d = await Db(); var (e, t, y, rem) = await Bal(d);
  await Hr(d).SetMaxDaysAsync(t, 5); await Leave(d, e); await Hr(d).RequestAsync(e, t, y, 1);
  var r = await d.Set<LeaveEncashment>().SingleAsync();
  await Hr(d, "hr2@example.local").DecideAsync(r.Id, true, "hr ok");
  await Fin(d).DecideAsync(r.Id, false, "no");
  Assert.Equal("Rejected", (await d.Set<LeaveEncashment>().SingleAsync()).Status); Assert.Equal(rem, await Remaining(d, e, t, y));
 }
}
