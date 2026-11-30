using Microsoft.EntityFrameworkCore;
using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Requests;
using PeopleHub.Domain.Entities;
using PeopleHub.Infrastructure.Persistence;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>US-PH3-008 part 3 (TC-PH3-008c-1 to 5): optional second-person publish rule. Default off. Illustrative.</summary>
public class WorkflowSecondPersonPublishTests
{
 class U(string email, bool grant = true) : ICurrentUser { public string Email => email; public int? EmployeeId => 1; public int UserId => 1; public bool IsAuthenticated => true; public bool IsInRole(string r) => true; public bool Can(string p) => grant; }
 static async Task<AppDbContext> Db() { var d = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options); await d.Database.OpenConnectionAsync(); await d.Database.MigrateAsync(); await SeedData.InitializeAsync(d, "Admin123!", "Demo123!", new DateTime(2026, 11, 24)); return d; }
 static WorkflowDrafts S(AppDbContext d, string email, bool grant = true) { var u = new U(email, grant); var c = new AppClock(TimeProvider.System); var a = new AuditService(d, u, c); return new(d, u, a, c, new WorkflowService(d, u, a)); }
 static async Task Draft(AppDbContext d, string author) { var s = S(d, author); await s.StartAsync("Leave"); await s.AddStepAsync("Leave", ApproverType.Role, [Roles.FinanceManager], 30); }

 [Fact] public async Task TC_PH3_008c_1_DefaultOffAuthorCanPublish()
 {
  await using var d = await Db(); await Draft(d, "a@example.local");
  Assert.False(await S(d, "a@example.local").SecondPersonAsync());
  await S(d, "a@example.local").PublishAsync("Leave"); Assert.Empty(await S(d, "a@example.local").ListAsync());
 }
 [Fact] public async Task TC_PH3_008c_2_4_OnRefusesTheAuthorAndAllowsAnotherAdminWithBothNamesAudited()
 {
  await using var d = await Db(); await Draft(d, "a@example.local"); await S(d, "owner@example.local").SetSecondPersonAsync(true);
  await Assert.ThrowsAsync<DomainException>(() => S(d, "a@example.local").PublishAsync("Leave"));
  Assert.Single(await S(d, "a@example.local").ListAsync());
  await S(d, "b@example.local").PublishAsync("Leave");
  var row = await d.Set<AuditLog>().SingleAsync(a => a.Action == "Publish" && a.Entity == "Workflow");
  Assert.Contains("a@example.local", row.Details); Assert.Contains("b@example.local", row.Details);
 }
 [Fact] public async Task TC_PH3_008c_3_LastEditorIsAlsoRefused()
 {
  await using var d = await Db(); await Draft(d, "a@example.local"); await S(d, "owner@example.local").SetSecondPersonAsync(true);
  await S(d, "b@example.local").AddStepAsync("Leave", ApproverType.Role, [Roles.HRManager], 40);
  await Assert.ThrowsAsync<DomainException>(() => S(d, "b@example.local").PublishAsync("Leave"));
  await Assert.ThrowsAsync<DomainException>(() => S(d, "a@example.local").PublishAsync("Leave"));
  await S(d, "c@example.local").PublishAsync("Leave");
 }
 [Fact] public async Task TC_PH3_008c_5_SettingNeedsAccessAndIsAudited()
 {
  await using var d = await Db();
  await Assert.ThrowsAsync<DomainException>(() => S(d, "x@example.local", false).SetSecondPersonAsync(true));
  await S(d, "owner@example.local").SetSecondPersonAsync(true); await S(d, "owner@example.local").SetSecondPersonAsync(false);
  Assert.Equal(2, await d.Set<AuditLog>().CountAsync(a => a.Action == "WorkflowPublishRule"));
 }
}
