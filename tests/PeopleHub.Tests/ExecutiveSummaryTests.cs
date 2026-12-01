using Microsoft.EntityFrameworkCore;
using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Attendance;
using PeopleHub.Application.Modules.Employees;
using PeopleHub.Application.Modules.Leave;
using PeopleHub.Application.Modules.Platform;
using PeopleHub.Application.Modules.Reporting;
using PeopleHub.Application.Modules.Requests;
using PeopleHub.Domain.Entities;
using PeopleHub.Infrastructure.Persistence;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>US-PH3-010 part 2: executive month-over-month summary (TC-PH3-010-2-1 to 4).</summary>
public class ExecutiveSummaryTests
{
 class User(int employee = 4, params string[] grants) : ICurrentUser { public string Email => "exec@example.local"; public int? EmployeeId => employee; public int UserId => 1; public bool IsAuthenticated => true; public bool IsInRole(string r) => false; public bool Can(string p) => grants.Contains(p); }
 static async Task<AppDbContext> Db() { var d = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options); await d.Database.OpenConnectionAsync(); await d.Database.MigrateAsync(); await SeedData.InitializeAsync(d, "Admin123!", "Demo123!", new DateTime(2026, 11, 24)); return d; }
 static ReportService R(AppDbContext d, User who) { var c = new AppClock(TimeProvider.System); var scope = new AccessScope(d, who); var audit = new AuditService(d, who, c); var notify = new NotificationService(d, who, c); var flows = new WorkflowService(d, who, audit); var emp = new EmployeeService(d, scope, who, audit, c); return new(d, scope, who, new AttendanceService(d, scope, who, audit, notify, c, flows), new ApprovalService(d, scope, who, audit, notify, c, flows, new DelegationService(d, who, audit, c)), emp, new LeaveService(d, scope, who, audit, notify, c, flows), c); }

 [Fact] public async Task MatchesHeadcountReportForSameMonth()
 {
  await using var d = await Db();
  var u = new User(4, Perm.ScopeCompany, Perm.Reports);
  var exec = await R(d, u).BuildAsync("executive", 2026, 11);
  var hc = await R(d, u).BuildAsync("headcount", 2026, 11);
  Assert.Equal(["Metric", "This month", "Previous month", "Change"], exec.Columns);
  var head = exec.Rows.Single(r => r[0] == "Headcount at month end");
  Assert.Equal(hc.Rows.Sum(r => int.Parse(r[5])).ToString(), head[1]);
  var hires = exec.Rows.Single(r => r[0] == "Hires in month");
  Assert.Equal(hc.Rows.Sum(r => int.Parse(r[2])).ToString(), hires[1]);
  var exits = exec.Rows.Single(r => r[0] == "Exits in month");
  Assert.Equal(hc.Rows.Sum(r => int.Parse(r[4])).ToString(), exits[1]);
  Assert.Contains(exec.Rows, r => r[0] == "Turnover %");
  Assert.Contains(exec.Rows, r => r[0] == "Absence rate %");
 }

 [Fact] public async Task ChangeIsThisMinusPrevious()
 {
  await using var d = await Db();
  var u = new User(4, Perm.ScopeCompany, Perm.Reports);
  var exec = await R(d, u).BuildAsync("executive", 2026, 11);
  foreach (var r in exec.Rows.Where(r => r[1] != "-" && r[2] != "-" && !r[0].Contains('%') && !r[0].Contains("payroll")))
   Assert.Equal(int.Parse(r[1]) - int.Parse(r[2]), int.Parse(r[3]));
 }

 [Fact] public async Task PayrollRowNeedsFinanceGrant()
 {
  await using var d = await Db();
  var noFin = await R(d, new User(4, Perm.ScopeCompany, Perm.Reports)).BuildAsync("executive", 2026, 11);
  Assert.DoesNotContain(noFin.Rows, r => r[0].Contains("payroll"));
  var fin = await R(d, new User(4, Perm.ScopeCompany, Perm.Reports, Perm.ReportsFin)).BuildAsync("executive", 2026, 11);
  Assert.Contains(fin.Rows, r => r[0].Contains("payroll"));
 }

 [Fact] public async Task ScopedUserSeesOnlyOwnScope()
 {
  await using var d = await Db();
  var exec = await R(d, new User(4, Perm.Reports)).BuildAsync("executive", 2026, 11);
  var head = exec.Rows.Single(r => r[0] == "Headcount at month end");
  Assert.Equal("1", head[1]);
 }
}
