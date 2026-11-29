using PeopleHub.Domain.Entities;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>US-PH2-002 criterion: requests are validated against working schedules and non-working days (whole-day requests included).</summary>
public class LeaveWorkingScheduleTests
{
    static readonly Employee Emp = new() { Id = 1, ManagerId = 9, Status = EmployeeStatus.Active };
    static readonly LeaveType Annual = new() { Id = 1, Code = "ANN", Name = "Annual", DefaultDays = 21 };
    static readonly DateTime Today = new(2026, 11, 27);
    static readonly DateTime Fri = new(2026, 12, 4), Sat = new(2026, 12, 5), Sun = new(2026, 12, 6), Mon = new(2026, 11, 30), Tue = new(2026, 12, 1), Thu = new(2026, 12, 3), NextMon = new(2026, 12, 7);
    static LeaveRequest Make(DateTime s, DateTime e, IEnumerable<DateTime>? holidays = null, string? part = null, bool half = true) =>
        LeaveRequest.Create(Emp, Annual, new LeaveBalance { Entitled = 30 }, s, e, null, null, Today, holidays, part, null, half, false, 8);

    [Fact] public void WholeDayRequestOnlyOnTheWeekendIsRefused()
    { var ex = Assert.Throws<DomainException>(() => Make(Fri, Sat)); Assert.Equal("err.noWorkingDays", ex.Message); }
    [Fact] public void WeekendDaysInsideARangeAreNotDeducted() => Assert.Equal(2, Make(Thu, Sun).Days); // Thu + Sun, Fri and Sat are the weekend
    [Fact] public void HolidaysInsideARangeAreNotDeducted() => Assert.Equal(1, Make(Mon, Tue, new[] { Mon }).Days);
    [Fact] public void WholeDayRequestOnlyOnAHolidayIsRefused() => Assert.Throws<DomainException>(() => Make(Mon, Mon, new[] { Mon }));
    [Fact] public void HalfDayOnAHolidayOrWeekendIsRefused()
    { Assert.Throws<DomainException>(() => Make(Mon, Mon, new[] { Mon }, "AM")); Assert.Throws<DomainException>(() => Make(Sat, Sat, null, "PM")); }
}
