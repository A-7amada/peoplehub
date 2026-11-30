using PeopleHub.Domain.Entities;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>TC-SUB003, TC-SUB007, TC-SUB009: approved commercial defaults as pure rules. "Not final", illustrative.</summary>
public class SubscriptionRulesTests
{
    static readonly DateTime D0 = new(2026, 12, 1);
    [Theory]
    [InlineData(0, SubscriptionState.Trial)] [InlineData(13, SubscriptionState.Trial)] [InlineData(14, SubscriptionState.ReadOnly)] [InlineData(200, SubscriptionState.ReadOnly)]
    public void TrialLastsFourteenDaysThenReadOnlyNeverDeleted(int day, SubscriptionState expected) => Assert.Equal(expected, SubscriptionRules.StateFor(D0.AddDays(day), D0, false, null));
    [Fact] public void PaidCompanyIsActive() => Assert.Equal(SubscriptionState.Active, SubscriptionRules.StateFor(D0.AddDays(400), D0, true, null));
    [Theory]
    [InlineData(0, SubscriptionState.PastDue)] [InlineData(14, SubscriptionState.PastDue)] [InlineData(15, SubscriptionState.ReadOnly)] [InlineData(44, SubscriptionState.ReadOnly)] [InlineData(45, SubscriptionState.Suspended)]
    public void NonPaymentFullAccessThenReadOnlyThenSuspended(int day, SubscriptionState expected) => Assert.Equal(expected, SubscriptionRules.StateFor(D0.AddDays(day), D0.AddYears(-1), true, D0));
    [Fact] public void WritesAndExportFollowTheState()
    {
        Assert.True(SubscriptionRules.AllowsWrites(SubscriptionState.PastDue)); Assert.False(SubscriptionRules.AllowsWrites(SubscriptionState.ReadOnly)); Assert.False(SubscriptionRules.AllowsWrites(SubscriptionState.Suspended));
        Assert.True(SubscriptionRules.AllowsExport(SubscriptionState.ReadOnly)); Assert.False(SubscriptionRules.AllowsExport(SubscriptionState.Suspended));
    }
    [Fact] public void RemindersOnDaysZeroSevenThirteenOnly()
    {
        for (var d = 0; d <= 20; d++) Assert.Equal(d is 0 or 7 or 13, SubscriptionRules.ReminderDue(D0.AddDays(d), D0));
    }
    [Fact] public void UpgradeIsProratedOnThirtyDayMonthsAndNeverNegative()
    {
        Assert.Equal(1000m, SubscriptionRules.UpgradeProration(900m, 2900m, 15));
        Assert.Equal(0m, SubscriptionRules.UpgradeProration(2900m, 900m, 15));
        Assert.Equal(66.67m, SubscriptionRules.UpgradeProration(900m, 1000m, 20));
        Assert.Throws<ArgumentOutOfRangeException>(() => SubscriptionRules.UpgradeProration(1, 2, 31));
    }
    [Fact] public void DowngradeNeedsHeadcountToFit() { Assert.True(SubscriptionRules.DowngradeFits(25, 25)); Assert.False(SubscriptionRules.DowngradeFits(26, 25)); Assert.True(SubscriptionRules.DowngradeFits(500, 0)); }
    [Fact] public void DeletionDueAfterNinetyDaysUnlessLegalHold()
    {
        Assert.False(SubscriptionRules.DueForDeletion(D0.AddDays(90), D0, false)); Assert.True(SubscriptionRules.DueForDeletion(D0.AddDays(91), D0, false)); Assert.False(SubscriptionRules.DueForDeletion(D0.AddDays(500), D0, true));
    }
}
