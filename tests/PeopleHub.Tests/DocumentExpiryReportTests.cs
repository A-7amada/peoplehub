using PeopleHub.Application.Modules.Reporting;
using PeopleHub.Domain.Entities;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>US-PH2-019 document expiry report rows.</summary>
public class DocumentExpiryReportTests
{
 static Employee E(int id, EmployeeStatus st = EmployeeStatus.Active) => new() { Id = id, Code = "E" + id, FullName = "Emp " + id, Status = st };
 [Fact] public void ListsExpiredAndSoonOldestFirstSkipsFarAndLeavers()
 {
  var asOf = new DateTime(2031, 5, 31);
  var docs = new List<EmployeeDocument>
  {
   new() { Id = 1, EmployeeId = 1, Title = "Visa", ExpiresOn = new DateTime(2031, 7, 1) },
   new() { Id = 2, EmployeeId = 1, Title = "ID", ExpiresOn = new DateTime(2031, 5, 1) },
   new() { Id = 3, EmployeeId = 1, Title = "Far", ExpiresOn = new DateTime(2031, 12, 1) },
   new() { Id = 4, EmployeeId = 2, Title = "Gone", ExpiresOn = new DateTime(2031, 6, 1) },
   new() { Id = 5, EmployeeId = 1, Title = "NoDate", ExpiresOn = null },
   new() { Id = 6, EmployeeId = 1, Title = "Edge", ExpiresOn = new DateTime(2031, 8, 29) },
  };
  var rows = ReportService.DocumentExpiryRows(docs, [E(1), E(2, EmployeeStatus.Resigned)], asOf, 90);
  Assert.Equal(["ID", "Visa", "Edge"], rows.Select(r => r[2]).ToArray());
  Assert.Equal("-30", rows[0][4]); Assert.Equal("31", rows[1][4]); Assert.Equal("90", rows[2][4]);
 }
}
