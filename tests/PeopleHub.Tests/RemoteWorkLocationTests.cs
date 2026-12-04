using Microsoft.EntityFrameworkCore;
using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Attendance;
using PeopleHub.Application.Modules.Requests;
using PeopleHub.Domain.Entities;
using PeopleHub.Infrastructure.Persistence;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>US-RW-008/008a/008b/009: location proof (IP allowlist, GPS with consent), retention purge, and remote-work notifications.</summary>
public class RemoteWorkLocationTests
{
    static readonly DateTime Sun = new(2026, 3, 8); // a Sunday (working day in Egypt)
    class User(string email, int emp = 6, bool att = true) : ICurrentUser { public string Email => email; public int? EmployeeId => emp; public int UserId => 1; public bool IsAuthenticated => true; public bool IsInRole(string r) => true; public bool Can(string p) => p != Perm.AttManage || att; }
    static async Task<AppDbContext> Db() { var d = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options); await d.Database.OpenConnectionAsync(); await d.Database.MigrateAsync(); await SeedData.InitializeAsync(d, "Admin123!", "Demo123!", new DateTime(2026, 11, 24)); return d; }
    static AttendanceService Att(AppDbContext d, User u, AppClock c) { var a = new AuditService(d, u, c); var n = new NotificationService(d, u, c); return new(d, new AccessScope(d, u), u, a, n, c, new WorkflowService(d, u, a)); }
    static RemoteWorkService Rw(AppDbContext d, User u, AppClock c) { var a = new AuditService(d, u, c); var n = new NotificationService(d, u, c); return new(d, new AccessScope(d, u), u, a, n, c, new WorkflowService(d, u, a)); }
    static async Task CleanMonth(AppDbContext d, int emp)
    {
        d.RemoveRange(d.Set<AttendanceRecord>().Where(r => r.EmployeeId == emp && r.Date.Year == 2026 && r.Date.Month == 3));
        d.RemoveRange(d.Set<Holiday>().Where(h => h.Date.Year == 2026 && h.Date.Month == 3)); await d.SaveChangesAsync();
    }
    static async Task ApprovedDay(AppDbContext d, int emp, DateTime day)
    {
        var req = new RemoteWorkRequest { EmployeeId = emp, StartDate = day, EndDate = day, Reason = "focus", Days = 1, Status = RequestStatus.Approved, Route = "HR", StageIndex = 1 };
        req.ExpandedDays = [new RemoteWorkDay { Request = req, Date = day }];
        d.Add(req); await d.SaveChangesAsync();
    }
    static AppClock ClockAt(DateTime cairo) => new(new FakeTimeProvider(new DateTimeOffset(cairo, TimeSpan.FromHours(2))));
    static async Task SetProof(AppDbContext d, User u, AppClock c, RemoteProofMode mode, string? ips = null, double? lat = null, double? lon = null, bool keepRaw = false)
        => await Rw(d, u, c).SetRulesAsync(true, 4, "FullTime,PartTime,Contractor", true, 1, true, true, true, mode, ips, lat, lon, 500, keepRaw, 30);

    // TC-RW-008a-1: the matcher handles plain IPs, CIDR, IPv6 and empty lists
    [Fact] public void IpAllowlistMatcher()
    {
        Assert.True(IpAllowlist.Matches("203.0.113.7", "203.0.113.0/24"));
        Assert.False(IpAllowlist.Matches("203.0.114.7", "203.0.113.0/24"));
        Assert.True(IpAllowlist.Matches("10.1.2.3", "10.1.2.3")); // plain IP = exact
        Assert.True(IpAllowlist.Matches("2001:db8::1", "2001:db8::/32"));
        Assert.False(IpAllowlist.Matches("2001:db9::1", "2001:db8::/32"));
        Assert.Null(IpAllowlist.Matches("10.0.0.1", "  ")); // nothing configured = Not checked
        Assert.False(IpAllowlist.Matches(null, "10.0.0.0/8")); // no client IP = cannot verify
        Assert.False(IpAllowlist.Matches("junk", "10.0.0.0/8"));
        Assert.True(IpAllowlist.Matches("192.168.1.5", "10.0.0.0/8, 192.168.0.0/16")); // multiple entries
    }

    // TC-RW-008a-2: matching IP verifies; only the result is stored by default
    [Fact] public async Task RemoteCheckInWithMatchingIpIsVerifiedWithoutRawStorage()
    {
        await using var d = await Db(); await CleanMonth(d, 6); await ApprovedDay(d, 6, Sun);
        var u = new User("hr@example.local"); var c = ClockAt(Sun.AddHours(9).AddMinutes(5));
        await SetProof(d, u, c, RemoteProofMode.IpAllowlist, "203.0.113.0/24");
        var eu = new User("emp@example.local", 6, att: false);
        await Att(d, eu, c).CheckInAsync("203.0.113.9");
        var rec = await d.Set<AttendanceRecord>().SingleAsync(r => r.EmployeeId == 6 && r.Date == Sun);
        Assert.Equal(LocationCheck.Verified, rec.LocationCheck);
        Assert.Null(rec.LocationRaw); Assert.Equal(AttendanceStatus.Present, rec.Status);
    }

    // TC-RW-008a-3: a non-matching IP is Unverified but the punch and the pay are untouched
    [Fact] public async Task NonMatchingIpIsUnverifiedButNeverBlocks()
    {
        await using var d = await Db(); await CleanMonth(d, 6); await ApprovedDay(d, 6, Sun);
        var u = new User("hr@example.local"); var c = ClockAt(Sun.AddHours(9).AddMinutes(5));
        await SetProof(d, u, c, RemoteProofMode.IpAllowlist, "203.0.113.0/24");
        var eu = new User("emp@example.local", 6, att: false);
        await Att(d, eu, c).CheckInAsync("198.51.100.4");
        var rec = await d.Set<AttendanceRecord>().SingleAsync(r => r.EmployeeId == 6 && r.Date == Sun);
        Assert.Equal(LocationCheck.Unverified, rec.LocationCheck);
        Assert.Equal(AttendanceStatus.Present, rec.Status); // never blocks, never deducts
    }

    // TC-RW-008a-4: raw IP kept only when opted in, and the purge clears it after retention
    [Fact] public async Task RawIpIsOptInAndPurgedAfterRetention()
    {
        await using var d = await Db(); await CleanMonth(d, 6); await ApprovedDay(d, 6, Sun);
        var u = new User("hr@example.local"); var c = ClockAt(Sun.AddHours(9).AddMinutes(5));
        await SetProof(d, u, c, RemoteProofMode.IpAllowlist, "203.0.113.0/24", keepRaw: true);
        var eu = new User("emp@example.local", 6, att: false);
        await Att(d, eu, c).CheckInAsync("203.0.113.9");
        var rec = await d.Set<AttendanceRecord>().SingleAsync(r => r.EmployeeId == 6 && r.Date == Sun);
        Assert.Equal("203.0.113.9", rec.LocationRaw);
        await new LocationRetentionPurge(d, c).PurgeAsync(); // within retention: kept
        Assert.NotNull((await d.Set<AttendanceRecord>().FindAsync(rec.Id))!.LocationRaw);
        var later = new AppClock(new FakeTimeProvider(new DateTimeOffset(Sun.AddDays(31), TimeSpan.FromHours(2))));
        await new LocationRetentionPurge(d, later).PurgeAsync(); // past retention: purged
        var after = await d.Set<AttendanceRecord>().FindAsync(rec.Id);
        Assert.Null(after!.LocationRaw);
        Assert.Equal(LocationCheck.Verified, after.LocationCheck); // the result survives
    }

    // TC-RW-008b-1: no consent = no read, even when coordinates arrive
    [Fact] public async Task GpsWithoutConsentIsUnverifiedAndStoresNothing()
    {
        await using var d = await Db(); await CleanMonth(d, 6); await ApprovedDay(d, 6, Sun);
        var u = new User("hr@example.local"); var c = ClockAt(Sun.AddHours(9).AddMinutes(5));
        await SetProof(d, u, c, RemoteProofMode.Gps, lat: 30.0444, lon: 31.2357, keepRaw: true);
        var eu = new User("emp@example.local", 6, att: false);
        await Att(d, eu, c).CheckInAsync(null, 30.0444, 31.2357);
        var rec = await d.Set<AttendanceRecord>().SingleAsync(r => r.EmployeeId == 6 && r.Date == Sun);
        Assert.Equal(LocationCheck.Unverified, rec.LocationCheck);
        Assert.Null(rec.LocationRaw); Assert.Null(rec.LocationDistanceBandM);
    }

    // TC-RW-008b-2/3: consent + inside the radius verifies with a coarse band; outside is unverified; revoke stops collection
    [Fact] public async Task GpsWithConsentVerifiesCoarselyAndRevokeStopsCollection()
    {
        await using var d = await Db(); await CleanMonth(d, 6); await ApprovedDay(d, 6, Sun);
        var u = new User("hr@example.local"); var c = ClockAt(Sun.AddHours(9).AddMinutes(5));
        await SetProof(d, u, c, RemoteProofMode.Gps, lat: 30.0444, lon: 31.2357);
        var eu = new User("emp@example.local", 6, att: false);
        await Rw(d, eu, c).ConsentGpsAsync();
        await Att(d, eu, c).CheckInAsync(null, 30.0446, 31.2359); // ~25 m away
        var rec = await d.Set<AttendanceRecord>().SingleAsync(r => r.EmployeeId == 6 && r.Date == Sun);
        Assert.Equal(LocationCheck.Verified, rec.LocationCheck);
        Assert.Equal(100, rec.LocationDistanceBandM); Assert.Null(rec.LocationRaw); // coarse only

        var t2 = new FakeTimeProvider(new DateTimeOffset(Sun.AddHours(18), TimeSpan.FromHours(2)));
        var c2 = new AppClock(t2);
        await Att(d, eu, c2).CheckOutAsync(null, 30.0446, 31.2359);
        Assert.Equal(LocationCheck.Verified, (await d.Set<AttendanceRecord>().FindAsync(rec.Id))!.LocationCheck);

        await Rw(d, eu, c2).RevokeGpsAsync();
        var rec2 = await d.Set<AttendanceRecord>().FindAsync(rec.Id);
        rec2!.CheckOut = null; await d.SaveChangesAsync();
        await Att(d, eu, c2).CheckOutAsync(null, 30.0446, 31.2359);
        Assert.Equal(LocationCheck.Unverified, (await d.Set<AttendanceRecord>().FindAsync(rec.Id))!.LocationCheck);
    }

    // TC-RW-008b-4: a point far outside the radius is unverified with the widest band
    [Fact] public async Task GpsOutsideRadiusIsUnverified()
    {
        await using var d = await Db(); await CleanMonth(d, 6); await ApprovedDay(d, 6, Sun);
        var u = new User("hr@example.local"); var c = ClockAt(Sun.AddHours(9).AddMinutes(5));
        await SetProof(d, u, c, RemoteProofMode.Gps, lat: 30.0444, lon: 31.2357);
        var eu = new User("emp@example.local", 6, att: false);
        await Rw(d, eu, c).ConsentGpsAsync();
        await Att(d, eu, c).CheckInAsync(null, 31.2001, 29.9187); // Alexandria, ~180 km away
        var rec = await d.Set<AttendanceRecord>().SingleAsync(r => r.EmployeeId == 6 && r.Date == Sun);
        Assert.Equal(LocationCheck.Unverified, rec.LocationCheck);
        Assert.Equal(25000, rec.LocationDistanceBandM);
        Assert.Equal(AttendanceStatus.Present, rec.Status); // still never blocks
    }

    // TC-RW-009-1: evening reminder for tomorrow's remote employee + one digest for the manager; once per day
    [Fact] public async Task EveningReminderAndManagerDigestRunOnce()
    {
        await using var d = await Db();
        var evening = ClockAt(new DateTime(2026, 3, 8, 19, 0, 0)); // tomorrow = Mon 2026-03-09
        await ApprovedDay(d, 6, new DateTime(2026, 3, 9));
        var job = new RemoteWorkReminders(d, evening);
        await job.RunAsync();
        var empUser = await d.Set<AppUser>().SingleAsync(u => u.EmployeeId == 6);
        var manager = (await d.Set<Employee>().FindAsync(6))!.ManagerId;
        var mgrUser = await d.Set<AppUser>().SingleAsync(u => u.EmployeeId == manager);
        Assert.Single(await d.Set<Notification>().Where(n => n.UserId == empUser.Id && n.TitleKey == "notif.remoteTomorrow").ToListAsync());
        Assert.Single(await d.Set<Notification>().Where(n => n.UserId == mgrUser.Id && n.TitleKey == "notif.remoteDigest").ToListAsync());
        await job.RunAsync(); // second tick the same evening: no duplicates
        Assert.Single(await d.Set<Notification>().Where(n => n.UserId == empUser.Id && n.TitleKey == "notif.remoteTomorrow").ToListAsync());
    }

    // TC-RW-009-2: nothing is sent before the evening
    [Fact] public async Task NoReminderBeforeTheEvening()
    {
        await using var d = await Db();
        var morning = ClockAt(new DateTime(2026, 3, 8, 10, 0, 0));
        await ApprovedDay(d, 6, new DateTime(2026, 3, 9));
        await new RemoteWorkReminders(d, morning).RunAsync();
        Assert.Empty(await d.Set<Notification>().Where(n => n.TitleKey == "notif.remoteTomorrow" || n.TitleKey == "notif.remoteDigest").ToListAsync());
    }

    // TC-RW-008-1: policy validation rejects bad allowlists and GPS mode without a company point
    [Fact] public async Task ProofSettingsAreValidated()
    {
        await using var d = await Db(); var u = new User("hr@example.local"); var c = new AppClock(TimeProvider.System);
        await Assert.ThrowsAsync<DomainException>(() => SetProof(d, u, c, RemoteProofMode.IpAllowlist, "not-an-ip"));
        await Assert.ThrowsAsync<DomainException>(() => SetProof(d, u, c, RemoteProofMode.Gps)); // no company point
        await SetProof(d, u, c, RemoteProofMode.IpAllowlist, "203.0.113.0/24");
        var rules = await Rw(d, u, c).RulesAsync();
        Assert.Equal(RemoteProofMode.IpAllowlist, rules.ProofMode);
        Assert.False(rules.KeepRawLocation); Assert.Equal(30, rules.LocationRetentionDays);
        Assert.True(await d.Set<AuditLog>().AnyAsync(a => a.Action == "RemoteRules" && a.Details.Contains("proof IpAllowlist")));
    }
}
