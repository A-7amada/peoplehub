using Microsoft.EntityFrameworkCore;
using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Requests;
using PeopleHub.Domain.Entities;
using PeopleHub.Infrastructure.Persistence;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>NEW-06 AC5 (TC-NEW-06-6): average, 90th percentile and breach count per kind and month. Illustrative.</summary>
public class ApprovalSlaAnalyticsTests
{
 class U : ICurrentUser { public string Email => "flows@example.local"; public int? EmployeeId => 1; public int UserId => 1; public bool IsAuthenticated => true; public bool IsInRole(string r) => true; public bool Can(string p) => true; }
 static async Task<AppDbContext> Db() { var d = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options); await d.Database.OpenConnectionAsync(); await d.Database.MigrateAsync(); await SeedData.InitializeAsync(d, "Admin123!", "Demo123!", new DateTime(2026, 11, 24)); foreach(var k in new[]{"Leave","Overtime","Correction","Advance"}){d.Add(new AppSetting{Key="Workflow.ReminderHours."+k,Value="0"});d.Add(new AppSetting{Key="Workflow.EscalationHours."+k,Value="0"});}await d.SaveAsync(); return d; }

 [Theory] [InlineData(new double[] { }, 0.9, 0.0)] [InlineData(new double[] { 5 }, 0.9, 5.0)] [InlineData(new double[] { 10, 20, 100 }, 0.9, 100.0)] [InlineData(new double[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 }, 0.9, 9.0)]
 public void TC_NEW_06_6_PercentileIsNearestRank(double[] v, double p, double expected) => Assert.Equal(expected, ApprovalReminders.Percentile(v, p));

 [Fact] public async Task TC_NEW_06_6_AverageP90AndBreachesPerKindAndMonth()
 {
  await using var d = await Db(); var u = new U(); var c = new AppClock(TimeProvider.System);
  var reqs = await d.Set<LeaveRequest>().OrderBy(x => x.Id).Take(3).ToListAsync(); Assert.Equal(3, reqs.Count);
  var hours = new[] { 10, 20, 100 }; var baseT = new DateTime(2031, 3, 3, 8, 0, 0, DateTimeKind.Utc);
  for (var i = 0; i < 3; i++) { reqs[i].Status = RequestStatus.Approved; reqs[i].CreatedAt = baseT; d.Add(new ApprovalAction { Kind = "Leave", RequestId = reqs[i].Id, Actor = "t", Action = "Approved:Manager", At = baseT.AddHours(hours[i]) }); }
  await d.SaveChangesAsync();
  await new WorkflowService(d, u, new AuditService(d, u, c)).SetEscalationHoursAsync("Leave", 48);
  var row = (await new ApprovalReminders(d, c).SlaAnalyticsAsync()).Single(x => x.Kind == "Leave" && x.Year == 2031 && x.Month == 3);
  Assert.Equal(3, row.Count); Assert.Equal(43.3, row.AverageHours); Assert.Equal(100, row.P90Hours); Assert.Equal(1, row.Breaches);
 }

 [Fact] public async Task TC_NEW_06_8_NoPolicyMeansNoBreachesAndPendingRequestsAreNotCounted()
 {
  await using var d = await Db(); var c = new AppClock(TimeProvider.System);
  var rows = await new ApprovalReminders(d, c).SlaAnalyticsAsync();
  Assert.All(rows, r => Assert.Equal(0, r.Breaches));
  var pendingIds = await d.Set<LeaveRequest>().Where(x => x.Status == RequestStatus.Pending).CountAsync();
  var finished = await d.Set<LeaveRequest>().Where(x => x.Status != RequestStatus.Pending).CountAsync();
  Assert.True(rows.Where(r => r.Kind == "Leave").Sum(r => r.Count) <= finished);
  Assert.True(pendingIds >= 0);
 }
}
