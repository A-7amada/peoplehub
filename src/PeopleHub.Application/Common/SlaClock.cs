using PeopleHub.Domain.Entities;
using PeopleHub.Application.Modules.Organization;
namespace PeopleHub.Application.Common;

/// <summary>US-PH3-007 service-level clock. "Elapsed" counts every hour (previous behaviour, default). "Working" does not count weekends or holidays that apply to the requester; each such day pauses the clock. Time zone is the application clock's (UTC), not per user. Illustrative defaults.</summary>
public static class SlaClock
{
    public const string SettingKey = "Workflow.SlaCalendar";
    public static bool IsWorking(string? mode) => string.Equals(mode, "Working", StringComparison.OrdinalIgnoreCase);

    /// <summary>Hours waited between two UTC instants. In Working mode, hours on non-working days are skipped.</summary>
    public static double Waited(DateTime fromUtc, DateTime toUtc, bool working, Func<DateTime, bool> isNonWorkingDay)
    {
        if (toUtc <= fromUtc) return 0;
        if (!working) return (toUtc - fromUtc).TotalHours;
        double total = 0; var cur = fromUtc;
        while (cur < toUtc)
        {
            var next = cur.Date.AddDays(1); if (next > toUtc) next = toUtc;
            if (!isNonWorkingDay(cur.Date)) total += (next - cur).TotalHours;
            cur = next;
        }
        return total;
    }

    public static Func<DateTime, bool> NonWorkingDays(Employee? e, IEnumerable<Holiday> holidays, IEnumerable<EmployeeAssignment> assignments)
    {
        var hs = holidays.ToList(); var asg = assignments.ToList();
        return d => AttendanceCalculator.IsWeekend(d) || (e != null && hs.Any(h => h.Date.Date == d.Date && HolidayCalendar.Applies(h, e, d, asg)));
    }
}
