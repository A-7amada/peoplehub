using PeopleHub.Domain.Entities;
using PeopleHub.Domain.Interfaces;
using PeopleHub.Application.Common;
namespace PeopleHub.Application.Modules.Attendance;

/// <summary>US-RW-008a/008b: purges raw location (IP or coordinates) after the company-configured retention window
/// (Remote.LocationRetentionDays, default 30). The Verified/Unverified result and the coarse band are kept.</summary>
public class LocationRetentionPurge(IRepository repo, AppClock clock)
{
    public async Task PurgeAsync()
    {
        var settings = await repo.ToListAsync(repo.Query<AppSetting>().Where(x => x.Key == "Remote.LocationRetentionDays"));
        var days = int.TryParse(settings.FirstOrDefault()?.Value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var d) ? Math.Clamp(d, 1, 365) : 30;
        var cutoff = clock.UtcNow.AddDays(-days);
        var rows = await repo.ToListAsync(repo.Query<AttendanceRecord>().Where(r => r.LocationRaw != null && r.LocationAt != null && r.LocationAt < cutoff));
        foreach (var r in rows) { r.LocationRaw = null; }
        if (rows.Count > 0) await repo.SaveAsync();
    }
}

/// <summary>US-RW-009: evening-before reminder for tomorrow's remote crew plus one digest per manager. In-app only, once per day each.</summary>
public class RemoteWorkReminders(IRepository repo, AppClock clock)
{
    public Task RunAsync() => repo.AtomicAsync(async () =>
    {
        if (clock.Now.Hour < 17) return; // evening run; the worker ticks every 15 minutes
        var tomorrow = clock.Today.AddDays(1);
        var days = await repo.ToListAsync(repo.Query<RemoteWorkDay>().Where(x => !x.Cancelled && x.Date == tomorrow && x.Request!.Status == RequestStatus.Approved)
            .Select(x => new { DayId = x.Id, EmpId = x.Request!.EmployeeId }));
        if (days.Count == 0) return;
        var done = await repo.ToListAsync(repo.Query<ApprovalReminder>().Where(x => x.OnDate == clock.Today && (x.Kind == "RemoteReminder" || x.Kind == "RemoteDigest")));
        var users = await repo.ToListAsync(repo.Query<AppUser>().Where(u => u.IsActive && u.EmployeeId != null));
        var emps = await repo.ToListAsync(repo.Query<Employee>());
        var stamp = tomorrow.ToString("yyyy-MM-dd");
        foreach (var day in days)
        {
            if (done.Any(x => x.Kind == "RemoteReminder" && x.RequestId == day.DayId)) continue;
            foreach (var u in users.Where(u => u.EmployeeId == day.EmpId))
            {
                repo.Add(new Notification { UserId = u.Id, TitleKey = "notif.remoteTomorrow", Details = stamp, Link = "/Attendance", CreatedAt = clock.UtcNow });
                repo.Add(new ApprovalReminder { Kind = "RemoteReminder", RequestId = day.DayId, StageIndex = 0, UserId = u.Id, OnDate = clock.Today, At = clock.UtcNow });
            }
        }
        foreach (var g in days.GroupBy(x => emps.FirstOrDefault(e => e.Id == x.EmpId)?.ManagerId).Where(g => g.Key != null))
        {
            if (done.Any(x => x.Kind == "RemoteDigest" && x.RequestId == g.Key!.Value)) continue;
            var names = g.Select(x => emps.FirstOrDefault(e => e.Id == x.EmpId)?.FullName ?? "").Where(n => n.Length > 0).ToList();
            foreach (var u in users.Where(u => u.EmployeeId == g.Key!.Value))
            {
                repo.Add(new Notification { UserId = u.Id, TitleKey = "notif.remoteDigest", Details = $"{stamp}: {string.Join(", ", names)}", Link = $"/Attendance/Daily?date={stamp}", CreatedAt = clock.UtcNow });
                repo.Add(new ApprovalReminder { Kind = "RemoteDigest", RequestId = g.Key!.Value, StageIndex = 0, UserId = u.Id, OnDate = clock.Today, At = clock.UtcNow });
            }
        }
        await repo.SaveAsync();
    });
}
