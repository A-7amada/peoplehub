using Microsoft.EntityFrameworkCore;
using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Reporting;
using PeopleHub.Domain.Entities;
using PeopleHub.Infrastructure.Persistence;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>US-PH2-019 part 2: attendance and overtime datasets in the custom report builder (TC-PH2-019-2-1 to 6).</summary>
public class ReportBuilderPeriodTests
{
 class User(int employee = 4, params string[] grants) : ICurrentUser { public string Email => "rep@example.local"; public int? EmployeeId => employee; public int UserId => 1; public bool IsAuthenticated => true; public bool IsInRole(string r) => false; public bool Can(string p) => grants.Contains(p); }
 static async Task<AppDbContext> Db() { var d = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options); await d.Database.OpenConnectionAsync(); await d.Database.MigrateAsync(); await SeedData.InitializeAsync(d, "Admin123!", "Demo123!", new DateTime(2026, 11, 24)); return d; }
 static ReportBuilderService Svc(AppDbContext d, User u) => new(d, new AccessScope(d, u), u);

 [Fact] public async Task AttendanceDatasetReturnsMonthRowsWithColumns()
 {
  await using var d = await Db();
  d.Add(new AttendanceRecord { EmployeeId = 6, Date = new DateTime(2026, 12, 5), Status = AttendanceStatus.Late, LateMinutes = 25, Source = AttendanceSource.Manual });
  d.Add(new AttendanceRecord { EmployeeId = 6, Date = new DateTime(2026, 9, 5), Status = AttendanceStatus.Present, Source = AttendanceSource.Manual });
  await d.SaveAsync();
  var u = new User(4, Perm.ScopeCompany, Perm.Reports);
  var t = await Svc(d, u).RunAsync("attendance", null, null, 2026, 12);
  var code = (await d.Set<Employee>().FindAsync(6))!.Code;
  Assert.Contains("lateMinutes", t.Columns);
  var row = Assert.Single(t.Rows, r => r[0] == code && r[3] == "2026-12-05");
  Assert.Equal("Late", row[4]); Assert.Equal("25", row[5]);
  Assert.DoesNotContain(t.Rows, r => r[3].StartsWith("2026-09"));
 }

 [Fact] public async Task OvertimeDatasetReturnsMonthRows()
 {
  await using var d = await Db();
  d.Add(new OvertimeRequest { EmployeeId = 6, Date = new DateTime(2026, 12, 12), Hours = 3, Multiplier = 1.5m, Reason = "stocktake" });
  await d.SaveAsync();
  var u = new User(4, Perm.ScopeCompany, Perm.Reports);
  var t = await Svc(d, u).RunAsync("overtime", null, null, 2026, 12);
  var code = (await d.Set<Employee>().FindAsync(6))!.Code;
  var row = Assert.Single(t.Rows, r => r[0] == code && r[3] == "2026-12-12");
  Assert.Equal("3", row[4]); Assert.Equal("1.5", row[5]); Assert.Equal("Pending", row[6]);
 }

 [Fact] public async Task MonthlyDatasetsNeedReportsGrantAndValidMonth()
 {
  await using var d = await Db();
  var noReports = new User(4, Perm.ScopeCompany);
  await Assert.ThrowsAsync<DomainException>(() => Svc(d, noReports).RunAsync("attendance", null, null, 2026, 11));
  await Assert.ThrowsAsync<DomainException>(() => Svc(d, noReports).RunAsync("overtime", null, null, 2026, 11));
  var u = new User(4, Perm.ScopeCompany, Perm.Reports);
  await Assert.ThrowsAsync<DomainException>(() => Svc(d, u).RunAsync("attendance", null, null, 2026, 13));
 }

 [Fact] public async Task ScopedUserSeesOnlyOwnRows()
 {
  await using var d = await Db();
  d.Add(new AttendanceRecord { EmployeeId = 4, Date = new DateTime(2026, 12, 6), Status = AttendanceStatus.Present, Source = AttendanceSource.Manual });
  d.Add(new AttendanceRecord { EmployeeId = 6, Date = new DateTime(2026, 12, 6), Status = AttendanceStatus.Present, Source = AttendanceSource.Manual });
  await d.SaveAsync();
  var selfOnly = new User(4, Perm.Reports);
  var t = await Svc(d, selfOnly).RunAsync("attendance", null, null, 2026, 12);
  var code4 = (await d.Set<Employee>().FindAsync(4))!.Code;
  var code6 = (await d.Set<Employee>().FindAsync(6))!.Code;
  Assert.Contains(t.Rows, r => r[0] == code4);
  Assert.DoesNotContain(t.Rows, r => r[0] == code6);
 }

 [Fact] public async Task CsvExportMatchesTable()
 {
  await using var d = await Db();
  d.Add(new OvertimeRequest { EmployeeId = 6, Date = new DateTime(2026, 12, 12), Hours = 2, Multiplier = 2m, Reason = "quarter close" });
  await d.SaveAsync();
  var u = new User(4, Perm.ScopeCompany, Perm.Reports);
  var t = await Svc(d, u).RunAsync("overtime", null, null, 2026, 12);
  var csv = ReportService.ToCsv(t);
  Assert.Contains("2026-12-12", csv);
  Assert.Contains("\"multiplier\"", csv);
 }
}
