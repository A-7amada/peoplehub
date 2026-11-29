using PeopleHub.Application.Modules.Reporting;
using PeopleHub.Domain.Entities;
using Xunit;
namespace PeopleHub.Tests;
/// <summary>US-PH2-019 report rows for attendance exceptions and the recruitment pipeline (pure functions), plus key list coverage.</summary>
public class OperationalReportTests
{
 [Fact] public void ExceptionRowsListLateEarlyAndHalfPunchedPastDaysOnly()
 {
  var emps = new List<Employee> { new() { Id = 1, Code = "E1", FullName = "Fictional One" } };
  var today = new DateTime(2026, 11, 20);
  var recs = new List<AttendanceRecord>
  {
   new() { EmployeeId = 1, Date = new(2026, 11, 2), CheckIn = new(2026, 11, 2, 9, 30, 0), CheckOut = new(2026, 11, 2, 17, 0, 0), LateMinutes = 30 },
   new() { EmployeeId = 1, Date = new(2026, 11, 3), CheckIn = new(2026, 11, 3, 9, 0, 0), CheckOut = null },
   new() { EmployeeId = 1, Date = new(2026, 11, 20), CheckIn = new(2026, 11, 20, 9, 0, 0), CheckOut = null },
   new() { EmployeeId = 1, Date = new(2026, 11, 4), CheckIn = new(2026, 11, 4, 9, 0, 0), CheckOut = new(2026, 11, 4, 16, 0, 0), EarlyLeaveMinutes = 60 },
  };
  var rows = ReportService.ExceptionRows(recs, emps, today);
  Assert.Equal(["Late", "Missing check-out", "Early leave"], rows.Select(r => r[3]).ToArray());
  Assert.DoesNotContain(rows, r => r[2] == "2026-11-20");
 }
 [Fact] public void PipelineRowsCountEachStagePerOpening()
 {
  var job = new JobOpening { Id = 5, Title = "Fictional Analyst" };
  var c = new List<Candidate> { new() { JobOpeningId = 5, Job = job, Stage = CandidateStage.Applied }, new() { JobOpeningId = 5, Job = job, Stage = CandidateStage.Applied }, new() { JobOpeningId = 5, Job = job, Stage = CandidateStage.Hired } };
  var rows = ReportService.PipelineRows(c);
  Assert.Single(rows); Assert.Equal(["Fictional Analyst", "2", "0", "0", "0", "1", "0"], rows[0].ToArray());
 }
 [Fact] public void AllRequestedReportFamiliesAreListed() => Assert.All(new[] { "headcount", "movements", "leave", "attendanceexceptions", "overtime", "payroll", "pipeline" }, k => Assert.Contains(k, ReportService.ReportKeys));
}
