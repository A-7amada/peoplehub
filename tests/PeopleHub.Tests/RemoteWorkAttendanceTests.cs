using Microsoft.EntityFrameworkCore;
using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Attendance;
using PeopleHub.Application.Modules.Employees;
using PeopleHub.Application.Modules.Leave;
using PeopleHub.Application.Modules.Payroll;
using PeopleHub.Application.Modules.Platform;
using PeopleHub.Application.Modules.Reporting;
using PeopleHub.Application.Modules.Requests;
using PeopleHub.Domain.Entities;
using PeopleHub.Infrastructure.Persistence;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>US-RW-005..007: attendance source Remote, views/reports flag remote days, payroll neutrality (a remote day pays exactly like the same day on site).</summary>
public class RemoteWorkAttendanceTests
{
    static readonly DateTime Sun = new(2026, 3, 8); // a Sunday (working day in Egypt)
    class User(string email, int emp = 6, bool att = true) : ICurrentUser { public string Email => email; public int? EmployeeId => emp; public int UserId => 1; public bool IsAuthenticated => true; public bool IsInRole(string r) => true; public bool Can(string p) => p != Perm.AttManage || att; }
    static async Task<AppDbContext> Db() { var d = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options); await d.Database.OpenConnectionAsync(); await d.Database.MigrateAsync(); await SeedData.InitializeAsync(d, "Admin123!", "Demo123!", new DateTime(2026, 11, 24)); return d; }
    static AttendanceService Att(AppDbContext d, User u, AppClock c) { var a = new AuditService(d, u, c); var n = new NotificationService(d, u, c); return new(d, new AccessScope(d, u), u, a, n, c, new WorkflowService(d, u, a)); }
    static async Task CleanMonth(AppDbContext d, int emp)
    {
        d.RemoveRange(d.Set<AttendanceRecord>().Where(r => r.EmployeeId == emp && r.Date.Year == 2026 && r.Date.Month == 3));
        d.RemoveRange(d.Set<LeaveRequest>().Where(r => r.EmployeeId == emp && r.StartDate.Year == 2026 && r.StartDate.Month == 3));
        d.RemoveRange(d.Set<Holiday>().Where(h => h.Date.Year == 2026 && h.Date.Month == 3)); await d.SaveChangesAsync();
    }
    /// <summary>An approved remote request with one expanded day, written directly (the request flow itself is covered by RemoteWorkTests).</summary>
    static async Task<RemoteWorkRequest> ApprovedDay(AppDbContext d, int emp, DateTime day)
    {
        var req = new RemoteWorkRequest { EmployeeId = emp, StartDate = day, EndDate = day, Reason = "focus", Days = 1, Status = RequestStatus.Approved, Route = "HR", StageIndex = 1 };
        req.ExpandedDays = [new RemoteWorkDay { Request = req, Date = day }];
        d.Add(req); await d.SaveChangesAsync(); return req;
    }
    static AppClock ClockAt(DateTime cairo) => new(new FakeTimeProvider(new DateTimeOffset(cairo, TimeSpan.FromHours(2))));

    // TC-RW-005-1: check-in on an approved remote day is Source = Remote and follows the normal shift rules
    [Fact] public async Task CheckInOnApprovedRemoteDayMarksSourceRemote()
    {
        await using var d = await Db(); await CleanMonth(d, 6); await ApprovedDay(d, 6, Sun);
        var c = ClockAt(Sun.AddHours(9).AddMinutes(5)); // 09:05, inside the grace window
        var u = new User("emp@example.local", 6, att: false);
        await Att(d, u, c).CheckInAsync();
        var rec = await d.Set<AttendanceRecord>().SingleAsync(r => r.EmployeeId == 6 && r.Date == Sun);
        Assert.Equal(AttendanceSource.Remote, rec.Source);
        Assert.Equal(AttendanceStatus.Present, rec.Status); Assert.Equal(0, rec.LateMinutes);
        Assert.True(await Att(d, u, c).IsApprovedRemoteDayAsync(6, Sun));
        Assert.False(await Att(d, u, c).IsApprovedRemoteDayAsync(6, Sun.AddDays(1)));
    }

    // TC-RW-005-2: a normal day checks in as MobileApp as before
    [Fact] public async Task CheckInWithoutRemoteDayStaysMobileApp()
    {
        await using var d = await Db(); await CleanMonth(d, 6);
        var c = ClockAt(Sun.AddHours(9).AddMinutes(5));
        await Att(d, new User("emp@example.local", 6, att: false), c).CheckInAsync();
        Assert.Equal(AttendanceSource.MobileApp, (await d.Set<AttendanceRecord>().SingleAsync(r => r.EmployeeId == 6 && r.Date == Sun)).Source);
    }

    // TC-RW-005-3: check-in required (default) and no punch = Absent as usual; the day still counts as a remote day
    [Fact] public async Task NoPunchOnRemoteDayIsAbsentWhenCheckInRequired()
    {
        await using var d = await Db(); await CleanMonth(d, 6); var e = (await d.Set<Employee>().FindAsync(6))!;
        var c = new AppClock(TimeProvider.System); var u = new User("hr@example.local");
        var before = (await Att(d, u, c).SummariesAsync([e], 2026, 3))[6];
        await ApprovedDay(d, 6, Sun);
        var s = (await Att(d, u, c).SummariesAsync([e], 2026, 3))[6];
        Assert.Equal(before.AbsentDays, s.AbsentDays); // remote is a work place, not an excuse
        Assert.Equal(1, s.RemoteDays);
        var month = await Att(d, u, c).MonthAsync(6, 2026, 3);
        Assert.True(month.Single(r => r.Date == Sun).IsAbsent);
        Assert.True(month.Single(r => r.Date == Sun).OnRemote);
    }

    // TC-RW-005-4: check-in not required by policy = the remote day is present without a punch
    [Fact] public async Task NoPunchOnRemoteDayIsPresentWhenCheckInNotRequired()
    {
        await using var d = await Db(); await CleanMonth(d, 6); var e = (await d.Set<Employee>().FindAsync(6))!;
        d.Add(new AppSetting { Key = "Remote.RequireCheckInOut", Value = "false" }); await d.SaveChangesAsync();
        var c = new AppClock(TimeProvider.System); var u = new User("hr@example.local");
        var before = (await Att(d, u, c).SummariesAsync([e], 2026, 3))[6];
        await ApprovedDay(d, 6, Sun);
        var s = (await Att(d, u, c).SummariesAsync([e], 2026, 3))[6];
        Assert.Equal(before.AbsentDays - 1, s.AbsentDays);
        Assert.Equal(before.PresentDays + 1, s.PresentDays);
        Assert.Equal(1, s.RemoteDays);
        var month = await Att(d, u, c).MonthAsync(6, 2026, 3);
        Assert.False(month.Single(r => r.Date == Sun).IsAbsent);
    }

    // TC-RW-005-5: cancelled remote days stop counting
    [Fact] public async Task CancelledRemoteDayCountsForNothing()
    {
        await using var d = await Db(); await CleanMonth(d, 6); var e = (await d.Set<Employee>().FindAsync(6))!;
        var req = await ApprovedDay(d, 6, Sun);
        req.ExpandedDays[0].Cancelled = true; await d.SaveChangesAsync();
        var c = new AppClock(TimeProvider.System); var u = new User("hr@example.local");
        var s = (await Att(d, u, c).SummariesAsync([e], 2026, 3))[6];
        Assert.Equal(0, s.RemoteDays);
        Assert.False(await Att(d, u, c).IsApprovedRemoteDayAsync(6, Sun));
    }

    // TC-RW-005-6: overtime on remote days follows the policy switch
    [Fact] public async Task OvertimeOnRemoteDayFollowsThePolicy()
    {
        await using var d = await Db(); await CleanMonth(d, 6); await ApprovedDay(d, 6, Sun);
        var u = new User("emp@example.local", 6, att: false);
        var t = new FakeTimeProvider(new DateTimeOffset(Sun.AddHours(9), TimeSpan.FromHours(2)));
        var c = new AppClock(t);
        await Att(d, u, c).CheckInAsync();
        t.Advance(TimeSpan.FromHours(9)); // out at 18:00, one hour past the 17:00 end
        await Att(d, u, c).CheckOutAsync();
        Assert.Equal(60, (await d.Set<AttendanceRecord>().SingleAsync(r => r.EmployeeId == 6 && r.Date == Sun)).OvertimeMinutes); // default on, same rules

        d.Add(new AppSetting { Key = "Remote.OvertimeOnRemote", Value = "false" });
        var rec = await d.Set<AttendanceRecord>().SingleAsync(r => r.EmployeeId == 6 && r.Date == Sun);
        rec.CheckOut = null; rec.OvertimeMinutes = 0; await d.SaveChangesAsync();
        await Att(d, u, c).CheckOutAsync();
        Assert.Equal(0, (await d.Set<AttendanceRecord>().SingleAsync(r => r.EmployeeId == 6 && r.Date == Sun)).OvertimeMinutes);
    }

    // TC-RW-006-1: the daily board flags who is remote
    [Fact] public async Task DailyBoardFlagsRemoteEmployees()
    {
        await using var d = await Db(); await CleanMonth(d, 6); await ApprovedDay(d, 6, Sun);
        var c = new AppClock(TimeProvider.System); var u = new User("hr@example.local");
        var rows = await Att(d, u, c).DailyAsync(Sun, null);
        Assert.True(rows.Single(r => r.Employee.Id == 6).OnRemote);
        Assert.DoesNotContain(rows, r => r.Employee.Id != 6 && r.OnRemote);
    }

    // TC-RW-006-2: dashboard "remote today" KPI counts approved remote days in scope
    [Fact] public async Task DashboardCountsRemoteToday()
    {
        await using var d = await Db();
        var u = new User("hr@example.local"); var c = new AppClock(TimeProvider.System);
        await ApprovedDay(d, 6, c.Today); var a = new AuditService(d, u, c); var n = new NotificationService(d, u, c); var f = new WorkflowService(d, u, a);
        var att = Att(d, u, c);
        var approvals = new ApprovalService(d, new AccessScope(d, u), u, a, n, c, f, new DelegationService(d, u, a, c));
        var rep = new ReportService(d, new AccessScope(d, u), u, att, approvals, new EmployeeService(d, new AccessScope(d, u), u, a, c), new LeaveService(d, new AccessScope(d, u), u, a, n, c, f), c);
        var dash = await rep.DashboardAsync();
        Assert.Equal("1", dash.Kpis.Single(k => k.Key == "dash.remoteToday").Value);
    }

    // TC-RW-006-3: the attendance report carries a Remote days column that matches the records
    [Fact] public async Task AttendanceReportHasRemoteDaysColumn()
    {
        await using var d = await Db(); await CleanMonth(d, 6); await ApprovedDay(d, 6, Sun);
        var u = new User("hr@example.local"); var c = new AppClock(TimeProvider.System); var a = new AuditService(d, u, c); var n = new NotificationService(d, u, c); var f = new WorkflowService(d, u, a);
        var approvals = new ApprovalService(d, new AccessScope(d, u), u, a, n, c, f, new DelegationService(d, u, a, c));
        var rep = new ReportService(d, new AccessScope(d, u), u, Att(d, u, c), approvals, new EmployeeService(d, new AccessScope(d, u), u, a, c), new LeaveService(d, new AccessScope(d, u), u, a, n, c, f), c);
        var t = await rep.BuildAsync("attendance", 2026, 3);
        Assert.Equal("Remote days", t.Columns[^1]);
        Assert.Equal("1", t.Rows.Single(r => r[0] == "PH-006")[^1]);
    }

    // TC-RW-007-1: payroll neutrality - the same day remote or on site pays exactly the same
    [Fact] public async Task PayrollIsIdenticalForRemoteAndOnSiteDay()
    {
        await using var d = await Db(); var u = new User("pay@example.local"); await CleanMonth(d, 6);
        var c = new AppClock(TimeProvider.System); var a = new AuditService(d, u, c); var n = new NotificationService(d, u, c);
        var att = Att(d, u, c); var pay = new PayrollService(d, u, a, n, att, c);
        await ApprovedDay(d, 6, Sun);
        d.Add(new AttendanceRecord { EmployeeId = 6, Date = Sun, CheckIn = Sun.AddHours(9), CheckOut = Sun.AddHours(17), Source = AttendanceSource.MobileApp, Status = AttendanceStatus.Present, WorkedMinutes = 480 });
        await d.SaveChangesAsync();
        var run = await pay.CreateAsync(2026, 3);
        var onSite = await d.Set<PayrollLine>().SingleAsync(l => l.RunId == run && l.EmployeeId == 6);
        var rec = await d.Set<AttendanceRecord>().SingleAsync(r => r.EmployeeId == 6 && r.Date == Sun);
        rec.Source = AttendanceSource.Remote; await d.SaveChangesAsync();
        await pay.RecalculateAsync(run);
        var remote = await d.Set<PayrollLine>().SingleAsync(l => l.RunId == run && l.EmployeeId == 6);
        Assert.Equal(onSite.Gross, remote.Gross); Assert.Equal(onSite.Net, remote.Net);
        Assert.Equal(onSite.AbsenceDeduction, remote.AbsenceDeduction);
        Assert.Equal(onSite.Overtime, remote.Overtime);
    }
}
