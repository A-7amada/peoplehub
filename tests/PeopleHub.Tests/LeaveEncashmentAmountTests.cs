using PeopleHub.Domain.Entities;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>US-PH2-004 part 2, the amount only (TC-PH2-004b-1, 2, 5): day rate = monthly wage / 30, rounded to 2 decimals, shown as the leave line of the settlement estimate. The Basis setting, in-service refusal and HR plus Finance approvers are NOT built yet. Illustrative, not legally validated.</summary>
public class LeaveEncashmentAmountTests
{
 [Theory] [InlineData(3000, 5, 500.00)] [InlineData(1000, 1, 33.33)] [InlineData(1000, 2.5, 83.33)] [InlineData(3000, 0, 0.0)]
 public void TC_PH2_004b_1_2_DayRateIsWageOverThirtyRounded(double wage, double days, double expected)
 {
  var r = Settlement.Calculate((decimal)wage, new DateTime(2020, 1, 1), new DateTime(2026, 5, 31), (decimal)days, 0);
  Assert.Equal((decimal)expected, r.LeaveEncashment);
  Assert.Equal(r.ProratedSalary + r.LeaveEncashment + r.Gratuity, r.Total);
 }
 [Fact] public void TC_PH2_004b_5_NegativeDaysAreRefused() => Assert.Throws<DomainException>(() => Settlement.Calculate(3000, new DateTime(2020, 1, 1), new DateTime(2026, 5, 31), -1, 0));
}
