namespace PeopleHub.Domain.Entities;

/// <summary>Where a company stands commercially. Derived from dates only, so it can be recomputed and tested. Values are Ahmed's approved defaults (2026-11-30): "not final", illustrative.</summary>
public enum SubscriptionState { Trial, Active, PastDue, ReadOnly, Suspended }

/// <summary>US-SUB-003/007/009 pure rules. No database access. Pricing and periods are configuration defaults marked "not final".</summary>
public static class SubscriptionRules
{
    public const int TrialDays = 14;
    public const int PastDueFullAccessDays = 14;      // days 0 to 14 full access
    public const int PastDueReadOnlyDays = 30;        // then 30 days read-only with export
    public static readonly int[] ReminderDays = [0, 7, 13];
    public const int RetentionDaysAfterSuspension = 90;
    public const int BackupRetentionDays = 35;
    public const int ExitedEmployeeRetentionYears = 5;
    public const int DaysInBillingMonth = 30;

    /// <summary>Trial of 14 days from the start, then read-only (never deleted). Active after the platform records payment. Past due starts a 14-day full-access window, then 30 days read-only, then suspended.</summary>
    public static SubscriptionState StateFor(DateTime today, DateTime trialStart, bool paid, DateTime? pastDueSince)
    {
        if (pastDueSince is { } p)
        {
            var d = (today.Date - p.Date).Days;
            if (d <= PastDueFullAccessDays) return SubscriptionState.PastDue;
            if (d <= PastDueFullAccessDays + PastDueReadOnlyDays) return SubscriptionState.ReadOnly;
            return SubscriptionState.Suspended;
        }
        if (paid) return SubscriptionState.Active;
        return (today.Date - trialStart.Date).Days < TrialDays ? SubscriptionState.Trial : SubscriptionState.ReadOnly;
    }

    /// <summary>Company users can write only in Trial, Active and PastDue (full access window). Reading and export stay open in ReadOnly and Suspended is handled by the existing suspension.</summary>
    public static bool AllowsWrites(SubscriptionState s) => s is SubscriptionState.Trial or SubscriptionState.Active or SubscriptionState.PastDue;
    public static bool AllowsExport(SubscriptionState s) => s != SubscriptionState.Suspended;

    /// <summary>Reminder is due on days 0, 7 and 13 of past due.</summary>
    public static bool ReminderDue(DateTime today, DateTime pastDueSince) => ReminderDays.Contains((today.Date - pastDueSince.Date).Days);

    /// <summary>Upgrade is immediate. The extra amount is the monthly price difference for the days left in the current 30-day month, rounded to 2 decimals. Never negative; downgrades are scheduled, not charged here.</summary>
    public static decimal UpgradeProration(decimal oldMonthly, decimal newMonthly, int daysRemainingInMonth)
    {
        if (daysRemainingInMonth is < 0 or > DaysInBillingMonth) throw new ArgumentOutOfRangeException(nameof(daysRemainingInMonth));
        if (newMonthly <= oldMonthly) return 0m;
        return decimal.Round((newMonthly - oldMonthly) * daysRemainingInMonth / DaysInBillingMonth, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>A downgrade is allowed only when the active headcount fits the lower cap (0 = unlimited).</summary>
    public static bool DowngradeFits(int activeEmployees, int newCap) => newCap <= 0 || activeEmployees <= newCap;

    /// <summary>A suspended company is due for deletion or anonymisation 90 days after suspension, unless a legal hold is set. Listing only: nothing is deleted by this rule.</summary>
    public static bool DueForDeletion(DateTime today, DateTime suspendedOn, bool legalHold) => !legalHold && (today.Date - suspendedOn.Date).Days > RetentionDaysAfterSuspension;
}
