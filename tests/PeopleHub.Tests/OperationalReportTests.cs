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
 [Fact] public void SlaRowsCountWithinTargetAndPendingBeyondTarget_AndNoTargetMeansNoPercent()
 {
  var t0 = new DateTime(2026, 11, 2, 8, 0, 0);
  var items = new List<(string, Approvable)>
  {
   ("Leave", new LeaveRequest { Id = 1, Status = RequestStatus.Approved, CreatedAt = t0, DecidedAt = t0.AddHours(10) }),
   ("Leave", new LeaveRequest { Id = 2, Status = RequestStatus.Rejected, CreatedAt = t0, DecidedAt = t0.AddHours(30) }),
   ("Leave", new LeaveRequest { Id = 3, Status = RequestStatus.Pending, CreatedAt = t0 }),
   ("Overtime", new OvertimeRequest { Id = 4, Status = RequestStatus.Approved, CreatedAt = t0, DecidedAt = t0.AddHours(1) }),
  };
  var rows = ReportService.SlaRows(items, 2026, 11, new Dictionary<string, int> { ["Leave"] = 24 }, new DateTime(2026, 11, 20));
  Assert.Equal(["Leave", "24", "2", "1", "50", "1"], rows[0].ToArray());
  Assert.Equal(["Overtime", "not set", "1", "-", "-", "-"], rows[1].ToArray());
 }
 [Fact] public void RejectionRowsGroupReasonsPerKindAndCountBlankReasons()
 {
  var d = new DateTime(2026, 11, 5);
  var items = new List<(string, Approvable)>
  {
   ("Leave", new LeaveRequest { Id = 1, Status = RequestStatus.Rejected, CreatedAt = d, DecidedAt = d }),
   ("Leave", new LeaveRequest { Id = 2, Status = RequestStatus.Rejected, CreatedAt = d, DecidedAt = d }),
   ("Leave", new LeaveRequest { Id = 3, Status = RequestStatus.Rejected, CreatedAt = d, DecidedAt = d }),
   ("Leave", new LeaveRequest { Id = 4, Status = RequestStatus.Approved, CreatedAt = d, DecidedAt = d }),
  };
  var acts = new List<ApprovalAction> { new() { Kind = "Leave", RequestId = 1, Action = "Rejected:Manager", Comment = "Team coverage" }, new() { Kind = "Leave", RequestId = 2, Action = "Rejected:HR", Comment = "team coverage " } };
  var rows = ReportService.RejectionRows(items, acts, 2026, 11);
  Assert.Equal(["Leave", "team coverage", "2"], rows[0].ToArray()); Assert.Equal(["Leave", "(no reason given)", "1"], rows[1].ToArray());
 }
 [Fact] public void ValidationFindsUnknownRoleMissingApproverUnreachableStepAndEmptyDefinition()
 {
  var leave = new WorkflowDefinition { Kind = "Leave", Steps = [
   new() { Order = 1, Approver = ApproverType.Role, RoleCode = "ghost" },
   new() { Order = 2, Approver = ApproverType.Role, RoleCode = "hr" },
   new() { Order = 3, Approver = ApproverType.Role, RoleCode = "boss", Threshold = 400 },
   new() { Order = 4, Approver = ApproverType.DirectManager } ] };
  var ot = new WorkflowDefinition { Kind = "Overtime", Steps = [] };
  var issues = PeopleHub.Application.Modules.Requests.WorkflowService.Validate([leave, ot], new HashSet<string> { "hr", "boss" }, [("Employee", true), ("boss", false)]);
  Assert.Equal(["Leave:1:unknownRole", "Leave:2:noApprover", "Leave:3:noApprover", "Leave:3:unreachable", "Overtime:0:noSteps"], issues.Select(i => i.Kind + ":" + i.Order + ":" + i.Code).ToArray());
  Assert.Empty(PeopleHub.Application.Modules.Requests.WorkflowService.Validate([new WorkflowDefinition { Kind = "Advance", Steps = [new() { Order = 1, Approver = ApproverType.Role, RoleCode = "hr" }] }], new HashSet<string> { "hr" }, [("hr", true)]));
 }
}
