using PeopleHub.Application.Modules.Attendance;
using PeopleHub.Domain.Entities;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>Part-day unpaid leave reaches payroll as a decimal share of a day (US-PH2-001/002). Illustrative, not legally validated: 30-day month basis.</summary>
public class PartDayPayrollTests
{
    static PayrollLine Calc(decimal basic, decimal absent) { var l = new PayrollLine(); PayrollCalculator.Apply(l, new PayrollInput(basic, 0, 0, 0, absent, 0, 0, 0, 0)); return l; }

    [Fact] public void HalfADayDeductsHalfTheDailyRate() => Assert.Equal(500m, Calc(30000, 0.5m).AbsenceDeduction);
    [Fact] public void OneHourOfEightDeductsAnEighthOfTheDailyRate() => Assert.Equal(125m, Calc(30000, 0.125m).AbsenceDeduction);
    [Fact] public void WholeDaysAreUnchanged() => Assert.Equal(2000m, Calc(30000, 2m).AbsenceDeduction);
    [Fact] public void TheLineKeepsTheDecimalDays() => Assert.Equal(1.5m, Calc(30000, 1.5m).AbsentDays);
    [Fact] public void DeductibleDaysAddUnexcusedAbsencesAndUnpaidPartDays()
        => Assert.Equal(2.5m, new AttendanceSummary(22, 18, 0, 0, 2, 0, 1, 0.5m, 0, 0).DeductibleDays);
}
