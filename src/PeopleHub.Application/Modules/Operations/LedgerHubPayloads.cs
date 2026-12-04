using System.Text.Json;
using PeopleHub.Domain.Entities;
namespace PeopleHub.Application.Modules.Operations;

/// <summary>US-D2-003/005: builds the contract v1 payloads (docs/contracts/v1/events.json). Pure functions so every test case runs without a database.
/// Privacy: reads private employee fields (names, BasicSalary) solely to build the contracted sync payload; it is on the export-privacy audited list.</summary>
public static class LedgerHubPayloads
{
    public const int SchemaVersion = 1;

    static decimal R(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    /// <summary>The journal model, per tenant decision recorded in docs/LEDGERHUB.md: earning lines are booked per cost centre,
    /// statutory credits at company level, and non-contract deductions (absence, late, fixed, other) reduce the basic expense line
    /// so debits always equal credits. Bonus and mission allowance fold into allowances; the Martyrs fund folds into tax.</summary>
    public static string BuildPayrollPosted(string eventId, string runId, string period, int calcVersion, string currency,
        IReadOnlyList<PayrollLine> lines, ICountryPack pack, out decimal totalDebit, out decimal netPayable)
    {
        var perCentre = new Dictionary<string, decimal[]>();
        decimal employerIns = 0, empIns = 0, tax = 0, advances = 0, net = 0;
        foreach (var l in lines)
        {
            var cc = l.CostCenterSnapshot ?? "";
            if (!perCentre.TryGetValue(cc, out var a)) perCentre[cc] = a = new decimal[3];
            a[0] += R(l.Basic - l.AbsenceDeduction - l.LateDeduction - l.FixedDeduction - l.OtherDeduction);
            a[1] += R(l.Allowances + l.Bonus + l.MissionAllowance);
            a[2] += R(l.Overtime);
            var insurable = Math.Min(Math.Max(l.Basic + l.Allowances, pack.InsuranceMin), pack.InsuranceCap);
            employerIns += R(insurable * pack.EmployerInsuranceRate);
            empIns += R(l.Insurance);
            tax += R(l.Tax + l.Martyrs);
            advances += R(l.AdvanceInstallment);
            net += R(l.Net);
        }
        var jsonLines = new List<Dictionary<string, object>>();
        foreach (var (cc, a) in perCentre.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            void Debit(string component, decimal amount)
            {
                if (amount == 0) return;
                var d = new Dictionary<string, object> { ["component"] = component, ["amount"] = amount };
                if (cc.Length > 0) d["costCentreCode"] = cc;
                jsonLines.Add(d);
            }
            Debit(LedgerComponents.Basic, a[0]);
            Debit(LedgerComponents.Allowances, a[1]);
            Debit(LedgerComponents.Overtime, a[2]);
        }
        void Credit(string component, decimal amount)
        {
            if (amount == 0) return;
            jsonLines.Add(new Dictionary<string, object> { ["component"] = component, ["amount"] = amount });
        }
        if (employerIns != 0)
        {
            jsonLines.Insert(0, new Dictionary<string, object> { ["component"] = LedgerComponents.EmployerInsurance, ["amount"] = R(employerIns) });
            Credit(LedgerComponents.EmployerInsuranceDue, R(employerIns));
        }
        Credit(LedgerComponents.EmployeeInsurance, R(empIns));
        Credit(LedgerComponents.Tax, R(tax));
        Credit(LedgerComponents.Advances, R(advances));
        Credit(LedgerComponents.NetPayable, R(net));
        // TC-D2-003: refuse to emit an unbalanced journal. Exact in decimal by construction; the check guards future edits.
        var debits = jsonLines.Where(x => LedgerComponents.Debits.Contains((string)x["component"])).Sum(x => (decimal)x["amount"]);
        var credits = jsonLines.Where(x => LedgerComponents.Credits.Contains((string)x["component"])).Sum(x => (decimal)x["amount"]);
        if (debits != credits) throw new DomainException("err.ledgerUnbalanced");
        totalDebit = debits; netPayable = R(net);
        return JsonSerializer.Serialize(new
        {
            id = eventId,
            type = "payroll.posted",
            data = new { runId, period, calcVersion, currency, lines = jsonLines }
        });
    }

    public static string BuildEmployeeUpsert(string eventId, string externalId, Employee e, string? costCentreCode)
    {
        var data = new Dictionary<string, object>
        {
            ["externalId"] = externalId, ["code"] = e.Code, ["nameAr"] = e.FullNameAr, ["nameEn"] = e.FullName,
            ["hireDate"] = e.HireDate.ToString("yyyy-MM-dd"), ["basicSalary"] = e.BasicSalary
        };
        if (!string.IsNullOrWhiteSpace(costCentreCode)) data["costCentreCode"] = costCentreCode;
        return JsonSerializer.Serialize(new { id = eventId, type = "employee.upsert", data });
    }

    public static string BuildEmployeeTerminate(string eventId, string externalId, DateTime date) =>
        JsonSerializer.Serialize(new { id = eventId, type = "employee.terminate", data = new { externalId, date = date.ToString("yyyy-MM-dd") } });

    public static string BuildCostCentreUpsert(string eventId, string code, string nameAr, string nameEn) =>
        JsonSerializer.Serialize(new { id = eventId, type = "costcentre.upsert", data = new { code, nameAr, nameEn } });
}
