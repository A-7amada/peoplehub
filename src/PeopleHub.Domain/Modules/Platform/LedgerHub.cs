namespace PeopleHub.Domain.Entities;

/// <summary>US-D2-001: the one LedgerHub link of a tenant. BaseUrl and KeyId are stored in clear;
/// ApiKey and SigningSecret are encrypted columns (AppDbContext.ApplyFieldEncryption), so no secret rests in the database in plain text and none is ever logged or shown.
/// Pairing happens against LedgerHub POST /api/v1/pair with a one-time code (ADR-003 on the LedgerHub side).</summary>
public class LedgerHubConnection
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string BaseUrl { get; set; } = "";
    /// <summary>The PeopleHub company id LedgerHub knows this tenant as (pairing companyId).</summary>
    public string CompanyId { get; set; } = "";
    public string KeyId { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string SigningSecret { get; set; } = "";
    /// <summary>Enabled or Disabled. A disabled link keeps its credentials but sends nothing.</summary>
    public string Status { get; set; } = "Disabled";
    public DateTime PairedAt { get; set; }
    public string PairedBy { get; set; } = "";
    public DateTime? LastDeliveryAt { get; set; }
    /// <summary>Short delivery note such as "202 Accepted" or "duplicate". Never a secret or payload.</summary>
    public string? LastDeliveryNote { get; set; }
    public string Actor { get; set; } = "";
    public DateTime At { get; set; }
}

/// <summary>US-D2-002: maps one payroll component (LedgerComponents.Names) to a LedgerHub account code, per tenant.
/// A run cannot be posted while a component it uses has no mapping. Every change is audited.</summary>
public class LedgerAccountMapping
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Component { get; set; } = "";
    public string AccountCode { get; set; } = "";
    public string Actor { get; set; } = "";
    public DateTime At { get; set; }
}

/// <summary>US-D2-003/006: posting state of one payroll run calculation version. One row per run and version,
/// written when posting is attempted; the run page and the reconciliation screen read it.</summary>
public class LedgerPayrollPosting
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int RunId { get; set; }
    public int CalcVersion { get; set; }
    /// <summary>Off (no enabled link), MappingMissing, Queued, Delivered, Duplicate or Failed.</summary>
    public string Status { get; set; } = "";
    /// <summary>Detail for the admin: missing component names or the delivery note. Never a secret.</summary>
    public string Detail { get; set; } = "";
    /// <summary>Outbox idempotency key of the queued event, for cross-reference.</summary>
    public string EventKey { get; set; } = "";
    /// <summary>PeopleHub totals at enqueue time, for the reconciliation screen (US-D2-006).</summary>
    public decimal TotalDebit { get; set; }
    public decimal NetPayable { get; set; }
    public string Actor { get; set; } = "";
    public DateTime At { get; set; }
}

/// <summary>The contract components of payroll.posted v1 (docs/contracts/v1/events.json). Debits are expense, credits are liability.</summary>
public static class LedgerComponents
{
    public const string Basic = "basic";
    public const string Allowances = "allowances";
    public const string Overtime = "overtime";
    public const string EmployerInsurance = "employerInsurance";
    public const string EmployerInsuranceDue = "employerInsuranceDue";
    public const string EmployeeInsurance = "employeeInsurance";
    public const string Tax = "tax";
    public const string Advances = "advances";
    public const string Loans = "loans";
    public const string NetPayable = "netPayable";
    public static readonly string[] Names = [Basic, Allowances, Overtime, EmployerInsurance, EmployerInsuranceDue, EmployeeInsurance, Tax, Advances, Loans, NetPayable];
    public static readonly string[] Debits = [Basic, Allowances, Overtime, EmployerInsurance];
    public static readonly string[] Credits = [EmployerInsuranceDue, EmployeeInsurance, Tax, Advances, Loans, NetPayable];
}
