using Microsoft.EntityFrameworkCore;
using PeopleHub.Infrastructure.Persistence;
using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Attendance;
using PeopleHub.Application.Modules.Employees;
using PeopleHub.Application.Modules.Payroll;
using PeopleHub.Application.Modules.Requests;
using PeopleHub.Domain.Entities;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>US-PH2-009 part 2: leaving-month proration (TC-PH2-009b-1 to 8). Default off keeps the previous behaviour. Illustrative, not legally validated.</summary>
public class PayrollLeavingProrationTests
{
 class User(string email, bool settings = true) : ICurrentUser { public string Email => email; public int? EmployeeId => 6; public int UserId => 1; public bool IsAuthenticated => true; public bool IsInRole(string r) => true; public bool Can(string p) => p != Perm.AdmSettings || settings; }
 static async Task<AppDbContext> Db() { var d = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options); await d.Database.OpenConnectionAsync(); await d.Database.MigrateAsync(); await SeedData.InitializeAsync(d, "Admin123!", "Demo123!", new DateTime(2026, 11, 24)); return d; }
 static PayrollService Pay(AppDbContext d, string email = "prep@example.local", bool settings = true) { var u = new User(email, settings); var c = new AppClock(TimeProvider.System); var a = new AuditService(d, u, c); var n = new NotificationService(d, u, c); return new(d, u, a, n, new AttendanceService(d, new AccessScope(d, u), u, a, n, c, new WorkflowService(d, u, a)), c); }

 static DateTime D(int day, int m = 5) => new DateTime(2031, m, day);

 [Theory] [InlineData(15, 15.0 / 30)] [InlineData(31, 1.0)] [InlineData(1, 1.0 / 30)]
 public void TC_PH2_009b_1_2_FactorIsDaysWorkedOverThirtyAndLastDayIsFull(int exitDay, double expected)
 {
  Assert.Equal(expected, (double)PayrollService.PeriodFactor(false, D(exitDay), new DateTime(2020, 1, 1), 2031, 5), 6);
 }

 [Fact] public void TC_PH2_009b_3_JoinedAndLeftInTheSameMonth()
 {
  Assert.Equal(10.0 / 30, (double)PayrollService.PeriodFactor(true, D(24), D(15), 2031, 5), 6);
  Assert.Equal(1.0, (double)PayrollService.PeriodFactor(false, null, D(15), 2031, 5), 6);
 }

 static async Task<(Employee e, int runId)> Leave(AppDbContext d, PayrollService p, EmployeeStatus to, DateTime exit, int year, int month)
 {
  var e = await d.Set<Employee>().Where(x => x.Status == EmployeeStatus.Active).OrderBy(x => x.Id).FirstAsync();
  e.HireDate = new DateTime(2020, 1, 1); e.Status = to;
  d.Add(new StatusHistory { EmployeeId = e.Id, From = EmployeeStatus.Active, To = to, At = exit, ChangedBy = "t" }); await d.SaveChangesAsync();
  return (e, await p.CreateAsync(year, month));
 }

 [Fact] public async Task TC_PH2_009b_5_OffKeepsThePreviousBehaviourTerminatedIsExcluded()
 {
  await using var d = await Db(); var p = Pay(d);
  var (e, id) = await Leave(d, p, EmployeeStatus.Terminated, D(15), 2031, 5);
  Assert.False(await p.ProrateLeavingAsync());
  Assert.Equal(0, await d.Set<PayrollLine>().CountAsync(l => l.RunId == id && l.EmployeeId == e.Id));
 }

 [Fact] public async Task TC_PH2_009b_1_6_OnPaysDaysWorkedAndRecalculationIsIdempotent()
 {
  await using var d = await Db(); var p = Pay(d);
  var (e, id) = await Leave(d, p, EmployeeStatus.Resigned, D(15), 2031, 5);
  await Pay(d, "owner@example.local").SetProrateLeavingAsync(true); Assert.True(await p.ProrateLeavingAsync());
  await p.RecalculateAsync(id);
  var b1 = (await d.Set<PayrollLine>().SingleAsync(l => l.RunId == id && l.EmployeeId == e.Id)).Basic;
  Assert.Equal(PayrollCalculator.Round(e.BasicSalary * 15m / 30m), b1);
  await p.RecalculateAsync(id);
  Assert.Equal(b1, (await d.Set<PayrollLine>().SingleAsync(l => l.RunId == id && l.EmployeeId == e.Id)).Basic);
  Assert.Equal(1, await d.Set<PayrollLine>().CountAsync(l => l.RunId == id && l.EmployeeId == e.Id));
 }

 [Fact] public async Task TC_PH2_009b_4_LeftBeforeTheMonthIsNotIncluded()
 {
  await using var d = await Db(); var p = Pay(d);
  await Pay(d, "owner@example.local").SetProrateLeavingAsync(true);
  var (e, id) = await Leave(d, p, EmployeeStatus.Terminated, D(20, 4), 2031, 5);
  await p.RecalculateAsync(id);
  Assert.Equal(0, await d.Set<PayrollLine>().CountAsync(l => l.RunId == id && l.EmployeeId == e.Id));
 }

 [Fact] public async Task TC_PH2_009b_2_LastDayExitIsPaidInFull()
 {
  await using var d = await Db(); var p = Pay(d);
  await Pay(d, "owner@example.local").SetProrateLeavingAsync(true);
  var (e, id) = await Leave(d, p, EmployeeStatus.Retired, D(31), 2031, 5);
  await p.RecalculateAsync(id);
  Assert.Equal(e.BasicSalary, (await d.Set<PayrollLine>().SingleAsync(l => l.RunId == id && l.EmployeeId == e.Id)).Basic);
 }

 [Fact] public async Task TC_PH2_009b_7_SettingNeedsAccessAndIsAudited()
 {
  await using var d = await Db();
  await Assert.ThrowsAsync<DomainException>(() => Pay(d, "x@example.local", false).SetProrateLeavingAsync(true));
  await Pay(d, "owner@example.local").SetProrateLeavingAsync(true); await Pay(d, "owner@example.local").SetProrateLeavingAsync(false);
  Assert.Equal(2, await d.Set<AuditLog>().CountAsync(a => a.Action == "PayrollProrateLeaving"));
 }
}
