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
}
/// <summary>US-SUB-002 which plan a company is on. A company with no row is unlimited (the behaviour before plans existed).</summary>
public class CompanySubscription
{
    public int Id { get; set; }
    public int CompanyId { get; set; }
    public int PlanId { get; set; }
    public DateTime Since { get; set; }
    public string AssignedBy { get; set; } = "";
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
