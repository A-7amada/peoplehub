using Microsoft.EntityFrameworkCore;
using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Attendance;
using PeopleHub.Application.Modules.Requests;
using PeopleHub.Application.Modules.Platform;
using PeopleHub.Domain.Entities;
using PeopleHub.Infrastructure.Persistence;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>US-RW-001..004: remote work policy, requests (days and weekly pattern), approval, HR entry, eligibility overrides.</summary>
public class RemoteWorkTests
{
    static readonly Employee Emp = new() { Id = 6, ManagerId = 2, Status = EmployeeStatus.Active, HireDate = new DateTime(2020, 1, 1), EmploymentType = EmploymentType.FullTime };
    static readonly RemoteWorkRules On = new(Enabled: true, AllowSameDay: true, NoticeDays: 0);
    static readonly DateTime Sun = new(2026, 3, 1), Mon = new(2026, 3, 2), Tue = new(2026, 3, 3), Thu = new(2026, 3, 5), Fri = new(2026, 3, 6), NextSun = new(2026, 3, 8), NextTue = new(2026, 3, 10);
    static RemoteWorkRequest Make(DateTime s, DateTime e, string? wd = null, RemoteWorkRules? rules = null, DateTime? today = null, IEnumerable<DateTime>? holidays = null, bool retro = false)
        => RemoteWorkRequest.Create(Emp, s, e, wd, "focus time", today ?? new DateTime(2026, 2, 20), holidays, rules ?? On, retro);

    // TC-RW-001: policy
    [Fact] public void DisabledPolicyRefusesRequests() => Assert.Throws<DomainException>(() => RemoteWorkRequest.Create(Emp, Sun, Sun, null, "r", new DateTime(2026, 2, 20), null, new RemoteWorkRules()));
    [Fact] public void EmploymentTypeNotAllowedIsRefused()
    {
        var contractor = new Employee { Id = 9, Status = EmployeeStatus.Active, HireDate = new DateTime(2020, 1, 1), EmploymentType = EmploymentType.Contractor };
        Assert.Throws<DomainException>(() => RemoteWorkRequest.Create(contractor, Sun, Sun, null, "r", new DateTime(2026, 2, 20), null, new RemoteWorkRules(Enabled: true, EmploymentTypes: "FullTime")));
    }
    [Fact] public void PolicyParsingDefaultsAreOffAndFourDays()
    {
        var r = RemoteWorkService.ParseRules([]);
        Assert.False(r.Enabled); Assert.Equal(4, r.MaxDaysPerMonth); Assert.True(r.ApprovalNeeded); Assert.False(r.AllowSameDay); Assert.Equal(1, r.NoticeDays);
        Assert.True(r.Allows(EmploymentType.FullTime)); Assert.True(r.Allows(EmploymentType.Contractor));
    }

    // TC-RW-003: request shape
    [Fact] public void RangeExpandsToWorkingDaysAndRoutesManagerThenHr()
    {
        var m = Make(Sun, Tue);
        Assert.Equal(RequestStatus.Pending, m.Status); Assert.Equal(3, m.Days); Assert.Equal("Manager," + ApprovalStage.HR, m.Route);
        Assert.Equal(3, m.ExpandedDays.Count); Assert.Equal([Sun, Mon, Tue], m.ExpandedDays.Select(d => d.Date).ToArray());
    }
    [Fact] public void WeeklyPatternExpandsToMatchingWeekdaysOnly()
    {
        var m = Make(Sun, NextTue, "0,2"); // Sun + Tue
        Assert.Equal(4, m.Days); Assert.Equal([Sun, Tue, NextSun, NextTue], m.ExpandedDays.Select(d => d.Date).ToArray());
    }
    [Fact] public void WeekendsAndHolidaysAreSkipped()
    {
        Assert.Equal(2, Make(Thu, NextSun).Days); // Thu + Sun, Fri/Sat skipped
        Assert.Equal(2, Make(Sun, Tue, holidays: [Mon]).Days);
    }
    [Fact] public void InvalidPatternIsRefused() { Assert.Throws<DomainException>(() => Make(Sun, Tue, "x")); Assert.Throws<DomainException>(() => Make(Sun, Tue, "7")); }
    [Fact] public void OnlyWeekendIsRefused() => Assert.Throws<DomainException>(() => Make(Fri, new DateTime(2026, 3, 7)));
    [Fact] public void NoticeDaysRule()
    {
        var strict = new RemoteWorkRules(Enabled: true, NoticeDays: 2, AllowSameDay: false);
        var today = new DateTime(2026, 3, 1);
        Assert.Throws<DomainException>(() => Make(today, today, rules: strict, today: today)); // same day off
        Assert.Throws<DomainException>(() => Make(Mon, Mon, rules: strict, today: today)); // 1 day notice < 2
        Assert.Equal(1, Make(Tue, Tue, rules: strict, today: today).Days); // 2 days notice ok
        var sameDay = new RemoteWorkRules(Enabled: true, NoticeDays: 2, AllowSameDay: true);
        Assert.Equal(1, Make(today, today, rules: sameDay, today: today).Days); // same-day flag overrides
    }
    [Fact] public void RetroactiveBypassesNotice() => Assert.True(Make(Sun, Sun, rules: On, today: new DateTime(2026, 3, 4), retro: true).Retroactive);
    [Fact] public void CancelDayRules()
    {
        var m = Make(Sun, Tue); m.Id = 1; var i = 0; foreach (var d in m.ExpandedDays) d.Id = ++i;
        var today = new DateTime(2026, 3, 1);
        Assert.Throws<DomainException>(() => m.CancelDay(1, today)); // the day itself is too late
        Assert.Throws<DomainException>(() => m.CancelDay(99, today)); // unknown day
        m.CancelDay(3, today); Assert.True(m.ExpandedDays[2].Cancelled);
        Assert.Throws<DomainException>(() => m.CancelDay(3, today)); // already cancelled
    }
    [Fact] public void CancelApprovedNeedsApprovedAndReasonAndFreesDays()
    {
        var m = Make(Sun, Tue); var i = 0; foreach (var d in m.ExpandedDays) d.Id = ++i;
        Assert.Throws<DomainException>(() => m.CancelApproved("r", DateTime.UtcNow));
        m.Status = RequestStatus.Approved;
        Assert.Throws<DomainException>(() => m.CancelApproved(" ", DateTime.UtcNow));
        m.CancelApproved("plan changed", DateTime.UtcNow);
        Assert.Equal(RequestStatus.Cancelled, m.Status); Assert.Empty(m.ReservedDates());
    }

    // service-level tests on the seeded demo company (SQLite, real migrations)
    class User(string email, int emp = 6, bool att = true) : ICurrentUser { public string Email => email; public int? EmployeeId => emp; public int UserId => 1; public bool IsAuthenticated => true; public bool IsInRole(string r) => true; public bool Can(string p) => p != Perm.AttManage || att; }
    static async Task<AppDbContext> Db() { var d = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options); await d.Database.OpenConnectionAsync(); await d.Database.MigrateAsync(); await SeedData.InitializeAsync(d, "Admin123!", "Demo123!", new DateTime(2026, 11, 24)); return d; }
    static (RemoteWorkService svc, AppClock clock) Svc(AppDbContext d, User u) { var c = new AppClock(TimeProvider.System); var a = new AuditService(d, u, c); var n = new NotificationService(d, u, c); return (new(d, new AccessScope(d, u), u, a, n, c, new WorkflowService(d, u, a)), c); }
    static async Task Enable(AppDbContext d, int maxDays = 4, bool approval = true) { var (svc, _) = Svc(d, new User("hr@example.local", 1, true)); await svc.SetRulesAsync(true, maxDays, "FullTime,PartTime,Contractor", approval, 0, true, true, true); }
    static async Task<DateTime> CleanWindow(AppDbContext d, int emp)
    {   // a month ~5 months out, cleared of leave, holidays, missions and remote rows for the employee
        var start = DateTime.UtcNow.Date.AddMonths(5); start = new DateTime(start.Year, start.Month, 1);
        while (AttendanceCalculator.IsWeekend(start)) start = start.AddDays(1);
        d.RemoveRange(d.Set<LeaveRequest>().Where(r => r.EmployeeId == emp && r.StartDate.Year == start.Year && r.StartDate.Month == start.Month));
        d.RemoveRange(d.Set<MissionRequest>().Where(r => r.EmployeeId == emp && r.StartDate.Year == start.Year && r.StartDate.Month == start.Month));
        d.RemoveRange(d.Set<Holiday>().Where(h => h.Date.Year == start.Year && h.Date.Month == start.Month));
        await d.SaveChangesAsync(); return start;
    }

    // TC-RW-003-1: happy path pending with expanded rows
    [Fact] public async Task RequestCreatesPendingWithExpandedDays()
    {
        await using var d = await Db(); var u = new User("emp@example.local", 6, false); await Enable(d); var s = await CleanWindow(d, 6);
        var (svc, _) = Svc(d, u);
        await svc.RequestAsync(s, s.AddDays(1), null, "focus");
        var req = await d.Set<RemoteWorkRequest>().SingleAsync();
        Assert.Equal(RequestStatus.Pending, req.Status); Assert.Equal(2, req.Days);
        Assert.Equal(2, await d.Set<RemoteWorkDay>().CountAsync());
        Assert.Equal("Remote", (await d.Set<WorkflowDefinition>().Where(w => w.Kind == "Remote").CountAsync()) == 1 ? "Remote" : "");
    }

    // TC-RW-003-2: cap at request; eligibility override raises it (US-RW-002)
    [Fact] public async Task MonthlyCapEnforcedAndEligibilityOverrides()
    {
        await using var d = await Db(); var emp = new User("emp@example.local", 6, false); var hr = new User("hr@example.local", 1, true);
        await Enable(d, maxDays: 2); var s = await CleanWindow(d, 6);
        var (svc, _) = Svc(d, emp);
        await Assert.ThrowsAsync<DomainException>(() => svc.RequestAsync(s, s.AddDays(2), null, null)); // 3 working days > cap 2
        await svc.RequestAsync(s, s.AddDays(1), null, null);
        await Assert.ThrowsAsync<DomainException>(() => svc.RequestAsync(s.AddDays(3), s.AddDays(3), null, null)); // used 2, +1 > 2
        await Svc(d, hr).svc.GrantEligibilityAsync(6, 5, "fully remote role");
        await svc.RequestAsync(s.AddDays(3), s.AddDays(3), null, null); // override 5: ok
        var elig = await d.Set<RemoteWorkEligibility>().SingleAsync(); Assert.Equal(5, elig.MaxDaysPerMonth);
        Assert.True(await d.Set<AuditLog>().AnyAsync(a => a.Entity == "RemoteEligibility"));
    }

    // TC-RW-003-3: overlaps refused
    [Fact] public async Task OverlapWithLeaveMissionAndRemoteRefused()
    {
        await using var d = await Db(); var u = new User("emp@example.local", 6, false); await Enable(d, maxDays: 20); var s = await CleanWindow(d, 6);
        var (svc, _) = Svc(d, u);
        var e = (await d.Set<Employee>().FindAsync(6))!;
        var lt = await d.Set<LeaveType>().FirstAsync();
        d.Add(new LeaveRequest { EmployeeId = 6, LeaveTypeId = lt.Id, StartDate = s, EndDate = s, Days = 1, Status = RequestStatus.Approved, Route = "HR", StageIndex = 1, Reason = "x" });
        await d.SaveChangesAsync();
        await Assert.ThrowsAsync<DomainException>(() => svc.RequestAsync(s, s, null, null)); // leave on that day
        d.Add(MissionRequest.Create(e, s.AddDays(1), s.AddDays(1), "Cairo", "Audit", null, s.AddDays(-10), null));
        await d.SaveChangesAsync();
        await Assert.ThrowsAsync<DomainException>(() => svc.RequestAsync(s.AddDays(1), s.AddDays(1), null, null)); // mission
        await svc.RequestAsync(s.AddDays(2), s.AddDays(2), null, null);
        await Assert.ThrowsAsync<DomainException>(() => svc.RequestAsync(s.AddDays(2), s.AddDays(2), null, null)); // another remote day
    }

    // TC-RW-003-5: approval chain through the shared inbox; cap re-checked at approval
    [Fact] public async Task ApprovalThroughInboxManagerThenHr()
    {
        await using var d = await Db(); var u = new User("emp@example.local", 6, false); await Enable(d); var s = await CleanWindow(d, 6);
        var (svc, _) = Svc(d, u);
        await svc.RequestAsync(s, s.AddDays(1), null, "focus");
        var req = await d.Set<RemoteWorkRequest>().SingleAsync();
        var mgr = new User("mgr@example.local", 2, false);
        var clock = new AppClock(TimeProvider.System);
        var apm = new ApprovalService(d, new AccessScope(d, mgr), mgr, new AuditService(d, mgr, clock), new NotificationService(d, mgr, clock), clock, new WorkflowService(d, mgr, new AuditService(d, mgr, clock)), new DelegationService(d, mgr, new AuditService(d, mgr, clock), clock));
        await apm.ApproveAsync("Remote", req.Id, null);
        Assert.Equal(RequestStatus.Pending, (await d.Set<RemoteWorkRequest>().AsNoTracking().SingleAsync()).Status); // manager stage done, HR pending
        var hr = new User("hr@example.local", 1, true);
        var aph = new ApprovalService(d, new AccessScope(d, hr), hr, new AuditService(d, hr, clock), new NotificationService(d, hr, clock), clock, new WorkflowService(d, hr, new AuditService(d, hr, clock)), new DelegationService(d, hr, new AuditService(d, hr, clock), clock));
        await aph.ApproveAsync("Remote", req.Id, null);
        Assert.Equal(RequestStatus.Approved, (await d.Set<RemoteWorkRequest>().AsNoTracking().SingleAsync()).Status);
    }

    // TC-RW-004: HR retroactive entry; locked period blocks
    [Fact] public async Task HrRetroactiveEntryAndLockedPeriodGuard()
    {
        await using var d = await Db(); var hr = new User("hr@example.local", 1, true); await Enable(d);
        var past = new DateTime(2026, 10, 4); while (AttendanceCalculator.IsWeekend(past)) past = past.AddDays(1);
        d.Add(new AttendancePeriodLock { EmployeeId = 6, Year = past.Year, Month = past.Month }); await d.SaveChangesAsync();
        var (svc, _) = Svc(d, hr);
        var locked = await Assert.ThrowsAsync<DomainException>(() => svc.HrEnterAsync(6, past, past, null, null, "forgot to record")); // locked period
        Assert.Contains("attendanceLocked", locked.Message);
        var open = new DateTime(2026, 8, 2); while (AttendanceCalculator.IsWeekend(open)) open = open.AddDays(1); // Aug 2026: no lock, no finalized run
        await svc.HrEnterAsync(6, open, open, null, null, "forgot to record");
        var req = await d.Set<RemoteWorkRequest>().SingleAsync();
        Assert.Equal(RequestStatus.Approved, req.Status); Assert.True(req.Retroactive);
        Assert.True(await d.Set<ApprovalAction>().AnyAsync(a => a.Kind == "Remote" && a.Action == "HrEntered"));
    }

    // TC-RW-003-6: cancelled day frees the cap
    [Fact] public async Task CancelledDayFreesTheCap()
    {
        await using var d = await Db(); var u = new User("emp@example.local", 6, false); await Enable(d, maxDays: 2, approval: false); var s = await CleanWindow(d, 6);
        var (svc, clock) = Svc(d, u);
        await svc.RequestAsync(s, s.AddDays(1), null, null); // 2 days, auto-approved (policy)
        var req = await d.Set<RemoteWorkRequest>().SingleAsync();
        Assert.Equal(RequestStatus.Approved, req.Status); // approvalNeeded=false
        var day2 = await d.Set<RemoteWorkDay>().OrderBy(x => x.Date).LastAsync();
        await svc.CancelDayAsync(req.Id, day2.Id);
        await svc.RequestAsync(s.AddDays(2), s.AddDays(2), null, null); // cap freed
        Assert.Equal(2, await d.Set<RemoteWorkRequest>().CountAsync());
    }

    // TC-RW-001-2: settings validated + audited; policy change does not alter approved requests
    [Fact] public async Task SettingsValidatedAndAudited()
    {
        await using var d = await Db(); var hr = new User("hr@example.local", 1, true); var (svc, _) = Svc(d, hr);
        await Assert.ThrowsAsync<DomainException>(() => svc.SetRulesAsync(true, 99, "FullTime", true, 0, false, true, true));
        await Assert.ThrowsAsync<DomainException>(() => svc.SetRulesAsync(true, 4, "Nonsense", true, 0, false, true, true));
        await svc.SetRulesAsync(true, 4, "FullTime,PartTime", true, 1, false, true, true);
        var rules = await svc.RulesAsync();
        Assert.True(rules.Enabled); Assert.False(rules.Allows(EmploymentType.Contractor));
        Assert.True(await d.Set<AuditLog>().AnyAsync(a => a.Action == "RemoteRules"));
    }

    // TC-RW-001-3: tenant isolation of settings and requests
    class TenantCtx(int id) : PeopleHub.Application.Common.Tenancy.ITenantContext { public int TenantId => id; public bool IsPlatform => false; }
    [Fact] public async Task TenantIsolation()
    {
        await using var d = await Db(); var u = new User("emp@example.local", 6, false); await Enable(d); var s = await CleanWindow(d, 6);
        var (svc, _) = Svc(d, u);
        await svc.RequestAsync(s, s, null, null);
        // a second-tenant context sees none of tenant 1's settings or requests (global query filter; RLS proof in PostgresRlsTests)
        var t2 = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(d.Database.GetDbConnection()).Options, new TenantCtx(2));
        Assert.Equal(1, await d.Set<RemoteWorkRequest>().CountAsync());
        Assert.Equal(0, await t2.Set<RemoteWorkRequest>().CountAsync());
        Assert.Equal(0, await t2.Set<RemoteWorkDay>().CountAsync());
    }
}
