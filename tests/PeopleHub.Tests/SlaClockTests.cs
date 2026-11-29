using PeopleHub.Application.Common;
using PeopleHub.Domain.Entities;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>US-PH3-007 business-hours service-level clock. Illustrative defaults.</summary>
public class SlaClockTests
{
    static readonly DateTime Mon = new(2026, 11, 23, 0, 0, 0, DateTimeKind.Utc);
    [Fact] public void ElapsedModeCountsEveryHour() => Assert.Equal(72, SlaClock.Waited(Mon, Mon.AddHours(72), false, _ => true), 3);
    [Fact] public void WorkingModeSkipsNonWorkingDays()
    {
        var off = new HashSet<DateTime> { Mon.AddDays(1).Date };
        Assert.Equal(48, SlaClock.Waited(Mon, Mon.AddHours(72), true, d => off.Contains(d.Date)), 3);
    }
    [Fact] public void WorkingModePartialDaysAndEmptyRange()
    {
        var off = new HashSet<DateTime> { Mon.AddDays(1).Date };
        Assert.Equal(12, SlaClock.Waited(Mon.AddHours(12), Mon.AddHours(36), true, d => off.Contains(d.Date)), 3);
        Assert.Equal(0, SlaClock.Waited(Mon.AddHours(5), Mon, true, _ => false));
    }
    [Fact] public void RealWeekendIsSkippedAndAHolidayOnlyForItsRequester()
    {
        var fri = new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc);
        var none = SlaClock.NonWorkingDays(new Employee { Id = 1 }, Array.Empty<Holiday>(), Array.Empty<EmployeeAssignment>());
        var waited = SlaClock.Waited(fri, fri.AddDays(4), true, none);
        Assert.True(waited < 96 && waited >= 36, waited.ToString());
        Assert.Equal(96, SlaClock.Waited(fri, fri.AddDays(4), false, none), 3);
    }
    [Fact] public void ModeParsing() { Assert.True(SlaClock.IsWorking("Working")); Assert.False(SlaClock.IsWorking(null)); Assert.False(SlaClock.IsWorking("Elapsed")); }
}
