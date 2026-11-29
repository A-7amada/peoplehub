using Microsoft.EntityFrameworkCore;
using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Employees;
using PeopleHub.Domain.Entities;
using PeopleHub.Infrastructure.Persistence;
using Xunit;
namespace PeopleHub.Tests;
/// <summary>US-PH2-016 personal-information changes follow a configurable review rule.</summary>
public class ProfileChangeTests
{
 sealed class U(int? emp, bool hr, bool admin = false) : ICurrentUser { public string Email => emp == null ? "hr@example.local" : "emp@example.local"; public int? EmployeeId => emp; public int UserId => 1; public bool IsAuthenticated => true; public bool IsInRole(string r) => false; public bool Can(string p) => p == Perm.EmpManage ? hr : p == Perm.AdmSettings && admin; }
 static async Task<AppDbContext> Db() { var d = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options); await d.Database.OpenConnectionAsync(); await d.Database.MigrateAsync(); await SeedData.InitializeAsync(d, "Admin123!", "Demo123!", new DateTime(2026, 11, 24)); return d; }
 static ProfileChanges S(AppDbContext d, U u) { var c = new AppClock(TimeProvider.System); return new(d, u, new AuditService(d, u, c), c); }
 [Fact] public async Task DefaultRuleIsReview_ChangeWaitsForHr_AndSelfApprovalIsRefused()
 {
  await using var d = await Db(); var emp = new U(6, false);
  Assert.Equal("Review", await S(d, emp).ModeAsync());
  var before = (await d.Set<Employee>().FindAsync(6))!.Phone;
  await S(d, emp).RequestAsync("Phone", "+20 100 000 0000");
  Assert.Equal(before, (await d.Set<Employee>().AsNoTracking().SingleAsync(x => x.Id == 6)).Phone);
  var r = await d.Set<ProfileChangeRequest>().SingleAsync(); Assert.Equal("Pending", r.Status);
  await Assert.ThrowsAsync<DomainException>(() => S(d, emp).RequestAsync("Phone", "+20 111 111 1111"));
  await Assert.ThrowsAsync<DomainException>(() => S(d, new U(6, true)).DecideAsync(r.Id, true, ""));
  await Assert.ThrowsAsync<DomainException>(() => S(d, emp).DecideAsync(r.Id, true, ""));
  await S(d, new U(null, true)).DecideAsync(r.Id, true, "ok");
  Assert.Equal("+20 100 000 0000", (await d.Set<Employee>().AsNoTracking().SingleAsync(x => x.Id == 6)).Phone);
  Assert.Equal("Approved", (await d.Set<ProfileChangeRequest>().AsNoTracking().SingleAsync()).Status);
  await Assert.ThrowsAsync<DomainException>(() => S(d, new U(null, true)).DecideAsync(r.Id, true, ""));
 }
 [Fact] public async Task RejectLeavesDataAndDirectModeAppliesWithRecord_OnlyAllowedFieldsAndOwnRows()
 {
  await using var d = await Db(); var emp = new U(6, false); var hr = new U(null, true);
  await S(d, emp).RequestAsync("Address", "1 Fictional Street");
  var id = (await d.Set<ProfileChangeRequest>().SingleAsync()).Id; await S(d, hr).DecideAsync(id, false, "no");
  Assert.NotEqual("1 Fictional Street", (await d.Set<Employee>().AsNoTracking().SingleAsync(x => x.Id == 6)).Address);
  await Assert.ThrowsAsync<DomainException>(() => S(d, emp).RequestAsync("Iban", "X"));
  await Assert.ThrowsAsync<DomainException>(() => S(d, emp).RequestAsync("NationalId", "1"));
  await Assert.ThrowsAsync<DomainException>(() => S(d, emp).RequestAsync("Email", "not-an-email"));
  await Assert.ThrowsAsync<DomainException>(() => S(d, emp).SetModeAsync("Direct"));
  await S(d, new U(null, false, true)).SetModeAsync("Direct");
  var nv = (await d.Set<Employee>().AsNoTracking().SingleAsync(x => x.Id == 6)).MaritalStatus == "Married" ? "Single" : "Married";
  await S(d, emp).RequestAsync("MaritalStatus", nv);
  Assert.Equal(nv, (await d.Set<Employee>().AsNoTracking().SingleAsync(x => x.Id == 6)).MaritalStatus);
  Assert.Contains(await d.Set<ProfileChangeRequest>().ToListAsync(), x => x.Status == "Applied");
  Assert.Empty(await S(d, new U(7, false)).ListAsync());
  Assert.All(await S(d, emp).ListAsync(), x => Assert.Equal(6, x.EmployeeId));
 }
}
