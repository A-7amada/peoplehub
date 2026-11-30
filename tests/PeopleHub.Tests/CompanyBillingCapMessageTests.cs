using PeopleHub.Application.Modules.Platform;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>NEW-07 AC5 (TC-NEW-07-6): over-cap state and grace numbers on the company plan page. Pricing and limits are not final.</summary>
public class CompanyBillingCapMessageTests
{
 static CompanyBillingView.View V(int max, int now, int pct = 10, int days = 30) => new("Starter", max, now, [], PeopleHub.Domain.Entities.SubscriptionState.Active, pct, days);
 [Theory] [InlineData(10, 9, false, false)] [InlineData(10, 10, true, false)] [InlineData(10, 11, true, true)] [InlineData(0, 500, false, false)]
 public void CapFlags(int max, int now, bool atOrOver, bool over) { var v = V(max, now); Assert.Equal(atOrOver, v.AtOrOverCap); Assert.Equal(over, v.OverCap); }
 [Theory] [InlineData(10, 10, 11)] [InlineData(25, 10, 28)] [InlineData(100, 10, 110)]
 public void GraceLimitRoundsUp(int max, int pct, int expected) => Assert.Equal(expected, V(max, max, pct).GraceLimit);
 [Fact] public void NoGraceMeansLimitEqualsCap() => Assert.Equal(10, V(10, 10, 0, 0).GraceLimit);
}
