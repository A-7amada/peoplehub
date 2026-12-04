using Microsoft.EntityFrameworkCore;
using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Attendance;
using PeopleHub.Application.Modules.Payroll;
using PeopleHub.Application.Modules.Requests;
using PeopleHub.Domain.Entities;
using PeopleHub.Infrastructure.Persistence;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>MIS-001..006: employee missions. Approved mission working days are present (never absent, never late), payroll does not deduct them.</summary>
public class MissionTests
{
    static readonly Employee Emp = new() { Id = 6, ManagerId = 2, Status = EmployeeStatus.Active, HireDate = new DateTime(2020, 1, 1) };
    static readonly DateTime Today = new(2026, 12, 4);
    static readonly DateTime Sun = new(2026, 3, 1), Tue = new(2026, 3, 3), Thu = new(2026, 3, 5), Fri = new(2026, 3, 6), NextSun = new(2026, 3, 8);
    static MissionRequest Make(DateTime s, DateTime e, string? part = null, bool retro = false, MissionRules? rules = null, DateTime? today = null, IEnumerable<DateTime>? holidays = null)
        => MissionRequest.Create(Emp, s, e, "Alexandria", "Client visit", part, today ?? new DateTime(2026, 2, 20), holidays, rules, retro);

    // TC-MIS-001
    [Fact] public void ThreeDayMissionIsPendingAndRoutesManagerThenHr() { var m = Make(Sun, Tue); Assert.Equal(RequestStatus.Pending, m.Status); Assert.Equal(3, m.Days); Assert.Equal("Manager," + ApprovalStage.HR, m.Route); }
    [Fact] public void EndBeforeStartIsRefused() => Assert.Throws<DomainException>(() => Make(Tue, Sun));
    [Theory] [InlineData(null, "x")] [InlineData("x", null)] [InlineData(" ", "x")] public void DestinationAndPurposeAreRequired(string? dest, string? purpose)
        => Assert.Throws<DomainException>(() => MissionRequest.Create(Emp, Sun, Sun, dest, purpose, null, new DateTime(2026, 2, 20), null));
    [Fact] public void StartBeforeHireDateIsRefused() => Assert.Throws<DomainException>(() => MissionRequest.Create(new Employee { Id = 7, HireDate = new DateTime(2026, 3, 3) }, Sun, Tue, "a", "b", null, new DateTime(2026, 2, 20), null));
    [Fact] public void PastStartNeedsTheRetroactivePath() { Assert.Throws<DomainException>(() => Make(Sun, Sun, today: new DateTime(2026, 3, 4))); Assert.True(Make(Sun, Sun, retro: true, today: new DateTime(2026, 3, 4)).Retroactive); }
    [Fact] public void MissionOverWeekendCountsOnlyWorkingDays() => Assert.Equal(2, Make(Thu, NextSun).Days); // Thu + Sun, Fri/Sat skipped
    [Fact] public void HolidayInsideTheRangeIsNotCounted() => Assert.Equal(2, Make(Sun, Tue, holidays: [new DateTime(2026, 3, 2)]).Days);
    [Fact] public void OnlyAWeekendIsRefused() => Assert.Throws<DomainException>(() => Make(Fri, new DateTime(2026, 3, 7)));
    [Fact] public void HalfDayIsHalfADayOnOneWorkingDay() { Assert.Equal(0.5m, Make(Sun, Sun, "AM").Days); Assert.Throws<DomainException>(() => Make(Sun, Tue, "AM")); Assert.Throws<DomainException>(() => Make(Sun, Sun, "XX")); }
    [Fact] public void HalfDayCanBeSwitchedOff() => Assert.Throws<DomainException>(() => Make(Sun, Sun, "AM", rules: new MissionRules(AllowHalfDay: false)));
    [Fact] public void OverlapRulesAndMorningAfternoonCoexist()
    {
        var a = Make(Sun, Tue); a.Id = 1; var b = Make(Tue, Thu);
        Assert.True(b.Overlaps(a));
        var am = Make(Sun, Sun, "AM"); am.Id = 2; var pm = Make(Sun, Sun, "PM"); var am2 = Make(Sun, Sun, "AM");
        Assert.False(pm.Overlaps(am)); Assert.True(am2.Overlaps(am)); Assert.True(Make(Sun, Sun).Overlaps(am));
        var cancelled = Make(Sun, Tue); cancelled.Id = 3; cancelled.Status = RequestStatus.Cancelled; Assert.False(b.Overlaps(cancelled));
    }
    [Fact] public void ApprovedMissionCancelNeedsReasonAndRestoresNothingElse()
    {
        var m = Make(Sun, Tue); Assert.Throws<DomainException>(() => m.CancelApproved("r", DateTime.UtcNow)); // not approved yet
        m.Status = RequestStatus.Approved; Assert.Throws<DomainException>(() => m.CancelApproved(" ", DateTime.UtcNow));
        m.CancelApproved("trip cancelled", DateTime.UtcNow); Assert.Equal(RequestStatus.Cancelled, m.Status); Assert.False(m.Covers(Sun));
    }

    // service-level tests on the seeded demo company (SQLite, real migrations)
    class User(string email, int emp = 6, bool att = true) : ICurrentUser { public string Email => email; public int? EmployeeId => emp; public int UserId => 1; public bool IsAuthenticated => true; public bool IsInRole(string r) => true; public bool Can(string p) => p != Perm.AttManage || att; }
    static async Task<AppDbContext> Db() { var d = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options); await d.Database.OpenConnectionAsync(); await d.Database.MigrateAsync(); await SeedData.InitializeAsync(d, "Admin123!", "Demo123!", new DateTime(2026, 11, 24)); return d; }
    static AttendanceService Att(AppDbContext d, User u) { var c = new AppClock(TimeProvider.System); var a = new AuditService(d, u, c); var n = new NotificationService(d, u, c); return new(d, new AccessScope(d, u), u, a, n, c, new WorkflowService(d, u, a)); }
    static MissionService Mis(AppDbContext d, User u) { var c = new AppClock(TimeProvider.System); var a = new AuditService(d, u, c); var n = new NotificationService(d, u, c); return new(d, new AccessScope(d, u), u, a, n, c, new WorkflowService(d, u, a)); }
    static PayrollService Pay(AppDbContext d, User u) { var c = new AppClock(TimeProvider.System); var a = new AuditService(d, u, c); var n = new NotificationService(d, u, c); return new(d, u, a, n, Att(d, u), c); }
    static async Task CleanMonth(AppDbContext d, int emp)
    {
        d.RemoveRange(d.Set<AttendanceRecord>().Where(r => r.EmployeeId == emp && r.Date.Year == 2026 && r.Date.Month == 3));
        d.RemoveRange(d.Set<LeaveRequest>().Where(r => r.EmployeeId == emp && r.StartDate.Year == 2026 && r.StartDate.Month == 3));
        d.RemoveRange(d.Set<Holiday>().Where(h => h.Date.Year == 2026 && h.Date.Month == 3)); await d.SaveChangesAsync();
    }
    static async Task<MissionRequest> Approved(AppDbContext d, int emp, DateTime s, DateTime e, string? part = null)
    { var m = MissionRequest.Create((await d.Set<Employee>().FindAsync(emp))!, s, e, "Cairo", "Audit", part, new DateTime(2026, 2, 1), null); m.Status = RequestStatus.Approved; m.Route = "HR"; m.StageIndex = 1; d.Add(m); await d.SaveChangesAsync(); return m; }

    // TC-MIS-003-1, 003-6, 003-8
    [Fact] public async Task ApprovedMissionDaysArePresentNotAbsent_PendingOrRejectedStayAbsent()
    {
        await using var d = await Db(); var u = new User("x@example.local"); await CleanMonth(d, 6); var e = (await d.Set<Employee>().FindAsync(6))!;
        var svc = Att(d, u);
        var before = (await svc.SummariesAsync([e], 2026, 3))[6];
        var pending = MissionRequest.Create(e, Sun, Tue, "Cairo", "Audit", null, new DateTime(2026, 2, 1), null); d.Add(pending); await d.SaveChangesAsync();
        Assert.Equal(before.AbsentDays, (await svc.SummariesAsync([e], 2026, 3))[6].AbsentDays);
        pending.Status = RequestStatus.Rejected; await d.SaveChangesAsync();
        Assert.Equal(before.AbsentDays, (await svc.SummariesAsync([e], 2026, 3))[6].AbsentDays);
        pending.Status = RequestStatus.Approved; await d.SaveChangesAsync();
        var after = (await svc.SummariesAsync([e], 2026, 3))[6];
        Assert.Equal(before.AbsentDays - 3, after.AbsentDays); Assert.Equal(3, after.MissionDays); Assert.Equal(before.PresentDays + 3, after.PresentDays);
        var month = await svc.MonthAsync(6, 2026, 3);
        var day = month.Single(r => r.Date == Sun); Assert.False(day.IsAbsent); Assert.NotNull(day.Mission);
        Assert.True(month.Single(r => r.Date == NextSun).IsAbsent);
    }

    // TC-MIS-003-4: real punches are kept and no lateness is applied
    [Fact] public async Task RealPunchesAreKeptButMissionDayIsNeverLate()
    {
        await using var d = await Db(); var u = new User("x@example.local"); await CleanMonth(d, 6); var e = (await d.Set<Employee>().FindAsync(6))!;
        d.Add(new AttendanceRecord { EmployeeId = 6, Date = Sun, CheckIn = Sun.AddHours(11), CheckOut = Sun.AddHours(18), Status = AttendanceStatus.Late, LateMinutes = 120, WorkedMinutes = 420 }); await d.SaveChangesAsync();
        await Approved(d, 6, Sun, Sun);
        var s = (await Att(d, u).SummariesAsync([e], 2026, 3))[6];
        Assert.Equal(0, s.LateCount); Assert.Equal(0, s.LateMinutes); Assert.Equal(1, s.MissionDays);
        Assert.Equal(120, (await d.Set<AttendanceRecord>().SingleAsync(r => r.EmployeeId == 6 && r.Date == Sun)).LateMinutes);
    }

    // TC-MIS-003-5: half-day mission, other half follows the normal rule (unworked past half day deducts 0.5)
    [Fact] public async Task HalfDayMissionDeductsOnlyTheUnworkedHalf()
    {
        await using var d = await Db(); var u = new User("x@example.local"); await CleanMonth(d, 6); var e = (await d.Set<Employee>().FindAsync(6))!;
        var svc = Att(d, u); var before = (await svc.SummariesAsync([e], 2026, 3))[6];
        await Approved(d, 6, Sun, Sun, "AM");
        var s = (await svc.SummariesAsync([e], 2026, 3))[6];
        Assert.Equal(0.5m, s.MissionDays); Assert.Equal(before.AbsentDays - 1, s.AbsentDays); Assert.Equal(0.5m, s.MissionHalfAbsent); Assert.Equal(before.DeductibleDays - 0.5m, s.DeductibleDays);
    }

    // TC-MIS-004-1/2/3/5
    [Fact] public async Task PayrollDoesNotDeductMissionDays_AllowanceIsOffByDefaultAndConfigurable()
    {
        await using var d = await Db(); var u = new User("pay@example.local"); await CleanMonth(d, 6); var pay = Pay(d, u);
        var run0 = await pay.CreateAsync(2026, 3); var l0 = await d.Set<PayrollLine>().SingleAsync(l => l.RunId == run0 && l.EmployeeId == 6);
        Assert.True(l0.AbsenceDeduction > 0); Assert.Equal(0, l0.MissionDays);
        await Approved(d, 6, Sun, Tue);
        await pay.RecalculateAsync(run0); var l1 = await d.Set<PayrollLine>().SingleAsync(l => l.RunId == run0 && l.EmployeeId == 6);
        Assert.Equal(3, l1.MissionDays); Assert.Equal(0, l1.MissionAllowance);
        Assert.Equal(PayrollCalculator.Round((l0.AbsentDays - 3) * (l0.Basic / 30m)), l1.AbsenceDeduction);
        Assert.True(l1.Net > l0.Net);
        await Mis(d, u).SetRulesAsync(100m, true, true, false);
        await pay.RecalculateAsync(run0); var l2 = await d.Set<PayrollLine>().SingleAsync(l => l.RunId == run0 && l.EmployeeId == 6);
        Assert.Equal(300m, l2.MissionAllowance); Assert.Equal(l1.Gross + 300m, l2.Gross);
    }

    // TC-MIS-004-4: cancelling an approved mission and recalculating restores the deduction
    [Fact] public async Task CancellingAnApprovedMissionRestoresTheDeductionOnRecalculation()
    {
        await using var d = await Db(); var u = new User("pay@example.local"); await CleanMonth(d, 6); var pay = Pay(d, u);
        var m = await Approved(d, 6, Sun, Tue); var run = await pay.CreateAsync(2026, 3);
        var with = (await d.Set<PayrollLine>().SingleAsync(l => l.RunId == run && l.EmployeeId == 6)).AbsenceDeduction;
        await Mis(d, u).CancelApprovedAsync(m.Id, "trip cancelled"); await pay.RecalculateAsync(run);
        var without = (await d.Set<PayrollLine>().SingleAsync(l => l.RunId == run && l.EmployeeId == 6)).AbsenceDeduction;
        Assert.True(without > with);
        Assert.Equal(1, await d.Set<AuditLog>().CountAsync(a => a.Entity == "Mission" && a.Action == "Cancel"));
    }

    // TC-MIS-004 overtime off
    [Fact] public async Task OvertimeOnAMissionDayIsIgnoredUnlessTheSettingIsOn()
    {
        await using var d = await Db(); var u = new User("x@example.local"); await CleanMonth(d, 6); var e = (await d.Set<Employee>().FindAsync(6))!;
        d.Add(new OvertimeRequest { EmployeeId = 6, Date = Sun, Hours = 2, Reason = "x", Multiplier = 1.5m, Route = "Manager", StageIndex = 1, Status = RequestStatus.Approved }); await d.SaveChangesAsync();
        await Approved(d, 6, Sun, Sun);
        Assert.Equal(0, (await Att(d, u).SummariesAsync([e], 2026, 3))[6].OvertimeHours);
        await Mis(d, u).SetRulesAsync(0, true, true, true);
        Assert.Equal(2, (await Att(d, u).SummariesAsync([e], 2026, 3))[6].OvertimeHours);
    }

    // TC-MIS-001-1/3, TC-MIS-002-4
    [Fact] public async Task EmployeeRequestCreatesAPendingMission_OverlapIsRefused()
    {
        await using var d = await Db(); var u = new User("emp@example.local"); var svc = Mis(d, u);
        var start = new AppClock(TimeProvider.System).Today.AddDays(10); while (AttendanceCalculator.IsWeekend(start)) start = start.AddDays(1);
        await svc.RequestAsync(start, start, "Suez", "Site inspection", null);
        var m = await d.Set<MissionRequest>().SingleAsync(); Assert.Equal(RequestStatus.Pending, m.Status); Assert.Equal(6, m.EmployeeId);
        await Assert.ThrowsAsync<DomainException>(() => svc.RequestAsync(start, start, "Suez", "Again", null));
        Assert.True(await d.Set<WorkflowDefinition>().AnyAsync(w => w.Kind == "Mission"));
    }

    // TC-MIS-005
    [Fact] public async Task HrRetroactiveEntryIsAuditedAndBlockedByLockSettingAndPermission()
    {
        await using var d = await Db(); var hr = new User("hr@example.local", 8); var svc = Mis(d, hr); await CleanMonth(d, 6);
        await svc.HrEnterAsync(6, Sun, Tue, "Cairo", "Audit", null, "forgot to file");
        var m = await d.Set<MissionRequest>().SingleAsync(); Assert.Equal(RequestStatus.Approved, m.Status); Assert.True(m.Retroactive); Assert.Equal("hr@example.local", m.EnteredBy);
        Assert.True(await d.Set<AuditLog>().AnyAsync(a => a.Entity == "Mission" && a.Action == "Create" && a.Details.Contains("forgot to file")));
        Assert.True(await d.Set<ApprovalAction>().AnyAsync(a => a.Kind == "Mission" && a.Action == "HrEntered"));
        await Assert.ThrowsAsync<DomainException>(() => svc.HrEnterAsync(6, Sun, Tue, "Cairo", "Audit", null, "dup")); // overlap
        await Assert.ThrowsAsync<DomainException>(() => svc.HrEnterAsync(8, Thu, Thu, "a", "b", null, "own mission")); // not for self
        await Assert.ThrowsAsync<DomainException>(() => svc.HrEnterAsync(6, Thu, Thu, "a", "b", null, " ")); // reason required
        d.Add(new AttendancePeriodLock { EmployeeId = 6, Year = 2026, Month = 2, At = DateTime.UtcNow, Actor = "x", Reason = "closed" }); await d.SaveChangesAsync();
        await Assert.ThrowsAsync<DomainException>(() => svc.HrEnterAsync(6, new DateTime(2026, 2, 2), new DateTime(2026, 2, 2), "a", "b", null, "locked month"));
        await Mis(d, hr).SetRulesAsync(0, false, true, false);
        await Assert.ThrowsAsync<DomainException>(() => svc.HrEnterAsync(6, new DateTime(2026, 1, 12), new DateTime(2026, 1, 12), "a", "b", null, "setting off"));
        await Assert.ThrowsAsync<DomainException>(() => Mis(d, new User("n@example.local", 8, att: false)).HrEnterAsync(6, Thu, Thu, "a", "b", null, "no permission"));
    }

    [Fact] public async Task RetroactiveEntryIsBlockedWhenPayrollOfThatMonthIsFinalized()
    {
        await using var d = await Db(); var hr = new User("hr@example.local", 8); await CleanMonth(d, 6);
        var run = await Pay(d, hr).CreateAsync(2026, 3); (await d.Set<PayrollRun>().FindAsync(run))!.Status = PayrollStatus.Finalized; await d.SaveChangesAsync();
        await Assert.ThrowsAsync<DomainException>(() => Mis(d, hr).HrEnterAsync(6, Sun, Sun, "a", "b", null, "late"));
    }

    // TC-MIS-006-1 tenant isolation is covered by the generic tenant filter (MissionRequest carries TenantId); verify the column exists
    [Fact] public async Task MissionRequestIsTenantOwned()
    {
        await using var d = await Db(); await CleanMonth(d, 6); await Approved(d, 6, Sun, Sun);
        Assert.NotNull(d.Model.FindEntityType(typeof(MissionRequest))!.FindProperty("TenantId"));
    }

    // TC-MIS-006-2 export
    [Fact] public async Task ExportHasBilingualHeadersAndOnlyTheListedRows()
    {
        await using var d = await Db(); var u = new User("hr@example.local", 8); await CleanMonth(d, 6); await Approved(d, 6, Sun, Tue);
        var rows = await Mis(d, u).ListAsync(employeeId: 6, status: RequestStatus.Approved);
        var en = MissionService.ExportRows(rows, false); var ar = MissionService.ExportRows(rows, true);
        Assert.Equal("Employee", en[0][1]); Assert.Equal("الموظف", ar[0][1]); Assert.Equal(2, en.Count);
        Assert.Empty(await Mis(d, u).ListAsync(employeeId: 6, status: RequestStatus.Rejected));
    }

    // approval inbox kind
    [Fact] public void MissionIsAnApprovalKind() { Assert.Contains("Mission", ApprovalService.Kinds); Assert.Contains("Mission", WorkflowService.Kinds); Assert.Equal("Mission", ApprovalGroups.Kind(Make(Sun, Sun))); }
}
