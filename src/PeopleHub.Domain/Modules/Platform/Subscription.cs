namespace PeopleHub.Domain.Entities;
/// <summary>US-SUB-001 plan catalogue entry. Belongs to the platform, not to a company. MaxActiveEmployees 0 means unlimited. MonthlyPrice is a placeholder number the owner sets: nothing is billed from it. Illustrative defaults.</summary>
public class Plan
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public int MaxActiveEmployees { get; set; }
    public decimal MonthlyPrice { get; set; }
    public bool Active { get; set; } = true;
    /// <summary>US-SUB-001: a price or cap change is a new version (new Code, higher Version). Companies keep the row they were assigned. Prices are "not final" until the owner says so.</summary>
    public int Version { get; set; } = 1;
    public string Currency { get; set; } = "EGP";
    public string BillingPeriod { get; set; } = "Annual";
    public bool IsFinal { get; set; }
    /// <summary>Quote-only entry (above 300 employees, Gulf): no price is shown.</summary>
    public bool IsQuote { get; set; }
    /// <summary>US-SUB-002 over-cap grace: new employees may be added up to this percent above the cap, for at most GraceDays from the first over-cap day. Approved default 10 and 30.</summary>
    public int GracePercent { get; set; } = 10;
    public int GraceDays { get; set; } = 30;
}
/// <summary>US-SUB-002 which plan a company is on. A company with no row is unlimited (the behaviour before plans existed).</summary>
public class CompanySubscription
{
    public int Id { get; set; }
    public int CompanyId { get; set; }
    public int PlanId { get; set; }
    public DateTime Since { get; set; }
    public string AssignedBy { get; set; } = "";
    /// <summary>First day the company added an employee above its cap under the grace rule. Cleared when headcount is back under the cap.</summary>
    public DateTime? OverCapSince { get; set; }
    /// <summary>US-SUB-003: set when platform staff record a payment. Cleared state is a trial (Since is the trial start).</summary>
    public bool IsPaid { get; set; }
    /// <summary>First day of non-payment. Null when the company is not past due.</summary>
    public DateTime? PastDueSince { get; set; }
    /// <summary>Day the company reached the Suspended state (set by the lifecycle evaluation).</summary>
    public DateTime? SuspendedOn { get; set; }
    /// <summary>US-SUB-009: a legal hold stops deletion-due listing. Needs a reason.</summary>
    public bool LegalHold { get; set; }
    public string? LegalHoldReason { get; set; }
    /// <summary>US-SUB-007: a downgrade chosen now applies at renewal. Credit only, no refund.</summary>
    public int? PendingPlanId { get; set; }
}
/// <summary>US-SUB-004 monthly usage snapshot: active employees of one company on the day it was recorded. Written once, never updated.</summary>
public class UsageRecord
{
    public int Id { get; set; }
    public int CompanyId { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public int ActiveEmployees { get; set; }
    public DateTime RecordedAt { get; set; }
}
/// <summary>US-SUB-006 free part: a manual record that a bank transfer from a company was received. It is a note for the platform team, not an invoice and not proof of payment processing. Written once, never edited.</summary>
public class BankTransferRecord
{
    public int Id { get; set; }
    public int CompanyId { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "EGP";
    public string Reference { get; set; } = "";
    public DateTime ReceivedOn { get; set; }
    public string RecordedBy { get; set; } = "";
    public DateTime RecordedAt { get; set; }
}
