namespace PeopleHub.Domain.Entities;

public enum ComponentType { Earning = 0, Deduction = 1 }
public enum PayrollStatus { Draft = 0, HRReviewed = 1, FinanceApproved = 2, Finalized = 3, Paid = 4 }

public class SalaryComponent
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string NameAr { get; set; } = "";
    public ComponentType Type { get; set; }
    /// <summary>Fixed components have a standing amount per employee; variable ones come from attendance, requests or manual entry.</summary>
    public bool IsFixed { get; set; } = true;
    /// <summary>Optional allowance band (US-PH2-010): a structure amount for this component must lie inside [BandMin, BandMax]. Null means no limit on that side. Illustrative demo configuration.</summary>
    public decimal? BandMin { get; set; }
    public decimal? BandMax { get; set; }
    /// <summary>Optional percentage-based component: when set, the structure amount is this percent of the structure's basic, worked out when the structure is created and then stored as a fixed amount. Null means a fixed amount typed in.</summary>
    public decimal? PercentOfBasic { get; set; }
}

public class EmployeeSalaryComponent
{
    public int Id { get; set; }
    public int EmployeeId { get; set; }
    public int ComponentId { get; set; }
    public SalaryComponent? Component { get; set; }
    public decimal Amount { get; set; }
}

public class AdvanceRequest : Approvable
{
    public decimal Amount { get; set; }
    public int Installments { get; set; }
    public int StartYear { get; set; }
    public int StartMonth { get; set; }
    public decimal Paid { get; set; }
    public string Reason { get; set; } = "";
    public decimal Monthly => Installments > 0 ? Math.Round(Amount / Installments, 2) : 0;
    public decimal Remaining => Amount - Paid;

    public static AdvanceRequest Create(Employee e, decimal amount, int installments, int year, int month, string? reason)
    {
        if (amount <= 0 || decimal.Round(amount,2)!=amount || year is <2000 or >9998 || month is <1 or >12) throw new DomainException("err.advanceAmount");
        if (installments is < 1 or > 24) throw new DomainException("err.installments");
        if (amount > e.BasicSalary * 3) throw new DomainException("err.advanceLimit");
        return new AdvanceRequest { EmployeeId = e.Id, Amount = amount, Installments = installments, StartYear = year, StartMonth = month,
            Reason = reason?.Trim() ?? "", Route = ApprovalStage.HR + "," + ApprovalStage.Finance };
    }

    public bool DueIn(int year, int month) => Status == RequestStatus.Approved && Remaining > 0 && (year * 12 + month) >= (StartYear * 12 + StartMonth);
    public decimal InstallmentFor() => Math.Min(Monthly, Remaining);

    /// <summary>Withdraws an approved advance before any installment was deducted. Partly repaid advances need an owner policy, so they are refused.</summary>
    public void CancelUnpaid()
    {
        if (Status != RequestStatus.Approved || Paid != 0) throw new DomainException("err.notPending");
        Status = RequestStatus.Cancelled;
    }

    public void Settle()
    {
        if (Status != RequestStatus.Approved || Remaining <= 0) throw new DomainException("err.notPending");
        Paid = Amount;
    }
}

public class PayrollRun
{
    public int Id { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public PayrollStatus Status { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PaidAt { get; set; }
    public string? Note { get; set; }
    public int CalculationVersion { get; set; }
    public string? FinalizedBy { get; set; }
    public bool AdvancesApplied { get; set; }
    public string CorrectionStamp { get; set; } = "";
    public bool IsLocked => Status is PayrollStatus.Finalized or PayrollStatus.Paid;

    public void Review() => Move(PayrollStatus.Draft, PayrollStatus.HRReviewed);
    public void FinanceApprove() => Move(PayrollStatus.HRReviewed, PayrollStatus.FinanceApproved);
    public void Finalize() => Move(PayrollStatus.FinanceApproved, PayrollStatus.Finalized);

    public void MarkPaid(DateTime now)
    {
        Move(PayrollStatus.Finalized, PayrollStatus.Paid);
        PaidAt = now;
    }

    public void SendBack(string? reason)
    {
        if (Status is not (PayrollStatus.HRReviewed or PayrollStatus.FinanceApproved)) throw new DomainException("err.payrollState");
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainException("err.reasonRequired");
        Status = PayrollStatus.Draft;
        Note = reason.Trim();
    }

    /// <summary>Documented exceptional reopening of a closed run.</summary>
    public void Reopen(string? reason)
    {
        if (!IsLocked) throw new DomainException("err.payrollState");
        if (Status == PayrollStatus.Paid) throw new DomainException("err.payrollPaid");
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainException("err.reasonRequired");
        Status = PayrollStatus.Draft;
        Note = "Reopened: " + reason.Trim();
    }

    private void Move(PayrollStatus from, PayrollStatus to)
    {
        if (Status != from) throw new DomainException("err.payrollState");
        Status = to;
    }
}

public class PayrollLine
{
    public int Id { get; set; }
    public int RunId { get; set; }
    public int EmployeeId { get; set; }
    public Employee? Employee { get; set; }
    public string EmployeeCodeSnapshot { get; set; } = "";
    public string EmployeeNameSnapshot { get; set; } = "";
    public string EmployeeNameArSnapshot { get; set; } = "";
    public string DepartmentSnapshot { get; set; } = "";
    public string DepartmentArSnapshot { get; set; } = "";
    public string CostCenterSnapshot { get; set; } = "";
    public string BankSnapshot { get; set; } = "";
    public string IbanSnapshot { get; set; } = "";
    public decimal FixedDeduction { get; set; }
    public decimal Basic { get; set; }
    public decimal Allowances { get; set; }
    public decimal Overtime { get; set; }
    public decimal Bonus { get; set; }
    public decimal Gross { get; set; }
    public decimal LateDeduction { get; set; }
    public decimal AbsenceDeduction { get; set; }
    public decimal Insurance { get; set; }
    public decimal Tax { get; set; }
    public decimal Martyrs { get; set; }
    public decimal AdvanceInstallment { get; set; }
    public decimal OtherDeduction { get; set; }
    public decimal TotalDeductions { get; set; }
    public decimal Net { get; set; }
    /// <summary>Days deducted for absence and unpaid leave. Decimal so an unpaid half-day or hourly leave deducts only its share (US-PH2-001/002).</summary>
    public decimal AbsentDays { get; set; }
    public int LateMinutes { get; set; }
    public decimal OvertimeHours { get; set; }
    /// <summary>MIS-004: approved mission working days of the month (snapshot, informational: they are never absent days).</summary>
    public decimal MissionDays { get; set; }
    /// <summary>MIS-004: mission allowance (days x daily allowance, included in Gross and so taxed like other earnings). 0 when the setting is off.</summary>
    public decimal MissionAllowance { get; set; }
    public string? AdjustmentNote { get; set; }
    /// <summary>US-D1-001: the calculation steps that produced this line, written at run time. Null on lines from before the trace shipped; a locked run is never recomputed.</summary>
    public string? TraceJson { get; set; }
}

public record PayrollInput(decimal Basic, decimal Allowances, decimal OvertimeValueBase, decimal Bonus, decimal AbsentDays,
    int LateMinutes, decimal OvertimeWeightedHours, decimal AdvanceInstallment, decimal OtherDeduction, decimal MissionDays = 0m, decimal MissionAllowance = 0m);

/// <summary>Payroll rules using the 2026 Egyptian parameters as published by Deloitte, PwC and Law 91/2005 as amended. A demo: verify with a specialist before real use.</summary>
public static class PayrollCalculator
{
    public const decimal DaysPerMonth = 30m;
    public const decimal HoursPerDay = 8m;
    // Values come from the active country pack (Strategy, ADR-0007). They stay as constants for existing callers and tests.
    public const decimal InsuranceRate = EgyptPack.InsuranceRate;
    public const decimal InsuranceMin = EgyptPack.InsuranceMin;
    public const decimal InsuranceCap = EgyptPack.InsuranceCap;
    public const decimal AnnualExemption = EgyptPack.AnnualExemption;
    public const decimal MonthlyExemption = AnnualExemption / 12m;
    public const decimal MartyrsRate = EgyptPack.MartyrsRate;

    public static decimal Round(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    /// <summary>Annual brackets: 0-40k 0%, 40-55k 10%, 55-70k 15%, 70-200k 20%, 200-400k 22.5%, 400-600k 25%, above 27.5%.</summary>
    public static decimal AnnualTax(decimal annualTaxable) => AnnualTax(annualTaxable, EgyptPack.Y2026);

    /// <summary>Annual tax using the slabs of the given country pack.</summary>
    public static decimal AnnualTax(decimal annualTaxable, ICountryPack pack)
    {
        if (annualTaxable <= 0) return 0;
        decimal tax = 0, prev = 0;
        foreach (var (upTo, rate) in pack.TaxSlabs)
        {
            if (annualTaxable > prev) tax += (Math.Min(annualTaxable, upTo) - prev) * rate;
            prev = upTo;
        }
        return tax;
    }

    /// <summary>Monthly tax for a monthly taxable amount (already net of the personal exemption).</summary>
    public static decimal Tax(decimal monthlyTaxable) => Tax(monthlyTaxable, EgyptPack.Y2026);
    public static decimal Tax(decimal monthlyTaxable, ICountryPack pack) => monthlyTaxable <= 0 ? 0 : Round(AnnualTax(monthlyTaxable * 12m, pack) / 12m);

    public static decimal InsuranceOf(decimal insurableWage) => InsuranceOf(insurableWage, EgyptPack.Y2026);
    public static decimal InsuranceOf(decimal insurableWage, ICountryPack pack) => Round(Math.Min(Math.Max(insurableWage, pack.InsuranceMin), pack.InsuranceCap) * pack.InsuranceRate);

    /// <summary>The pack in force for a payroll period. A period before the first known pack keeps using the first pack, which is what the engine did before packs were effective-dated; that case is reported by <see cref="IsFallback"/>, not guessed silently.</summary>
    public static ICountryPack PackFor(int year, int month, string country = "EG")
    {
        try { return CountryPacks.Resolve(country, new DateTime(year, month, 1)); }
        catch (DomainException) when (country == "EG") { return EgyptPack.Y2026; }
    }
    public static bool IsFallback(int year, int month, string country = "EG") => !CountryPacks.Covers(country, new DateTime(year, month, 1));

    public static void Apply(PayrollLine l, PayrollInput i) => Apply(l, i, EgyptPack.Y2026);

    public static void Apply(PayrollLine l, PayrollInput i, ICountryPack pack) => ApplyTraced(l, i, pack);

    /// <summary>US-D1-001: the same calculation as Apply (one code path, identical totals), also returning the step-by-step trace.</summary>
    public static PayrollTrace ApplyTraced(PayrollLine l, PayrollInput i, ICountryPack pack)
    {
        var entries = new List<TraceEntry>();
        var daily = i.Basic / DaysPerMonth;
        var hourly = daily / HoursPerDay;
        l.Basic = Round(i.Basic);
        entries.Add(new("basic", $"basic {i.Basic:0.00}", "monthly basic (prorated on joining/leaving)", null, l.Basic));
        l.Allowances = Round(i.Allowances);
        entries.Add(new("allowances", $"allowances {i.Allowances:0.00}", "sum of fixed earning components", null, l.Allowances));
        l.Overtime = Round(i.OvertimeWeightedHours * hourly);
        entries.Add(new("overtime", $"{i.OvertimeWeightedHours:0.##} weighted h x hourly {hourly:0.00}", "weighted hours x basic/30/8", null, l.Overtime));
        l.Bonus = Round(i.Bonus);
        entries.Add(new("bonus", $"bonus {i.Bonus:0.00}", "approved or manual bonus", null, l.Bonus));
        l.MissionDays = i.MissionDays;
        l.MissionAllowance = Round(i.MissionAllowance);
        entries.Add(new("missionAllowance", $"{i.MissionDays:0.##} mission days, allowance {i.MissionAllowance:0.00}", "mission days x daily allowance (0 = off); mission days are never absence", null, l.MissionAllowance));
        l.Gross = l.Basic + l.Allowances + l.Overtime + l.Bonus + l.MissionAllowance;
        l.AbsentDays = i.AbsentDays;
        l.AbsenceDeduction = Round(i.AbsentDays * daily);
        entries.Add(new("absence", $"{i.AbsentDays:0.##} days x daily {daily:0.00}", "deductible days x basic/30", null, l.AbsenceDeduction));
        l.LateMinutes = i.LateMinutes;
        l.LateDeduction = Round(i.LateMinutes * (hourly / 60m));
        entries.Add(new("late", $"{i.LateMinutes} min x minute rate {hourly / 60m:0.0000}", "late minutes x basic/30/8/60", null, l.LateDeduction));
        var wage = i.Basic + i.Allowances;
        var clamped = Math.Min(Math.Max(wage, pack.InsuranceMin), pack.InsuranceCap);
        l.Insurance = Round(clamped * pack.InsuranceRate);
        var insSlices = new List<TraceSlice> { new($"insurable wage (basic + allowances) = {wage:0.00}", wage) };
        if (wage < pack.InsuranceMin) insSlices.Add(new($"below the floor, raised to {pack.InsuranceMin:0.00}", pack.InsuranceMin));
        else if (wage > pack.InsuranceCap) insSlices.Add(new($"above the cap, limited to {pack.InsuranceCap:0.00}", pack.InsuranceCap));
        else insSlices.Add(new($"inside [{pack.InsuranceMin:0.00}, {pack.InsuranceCap:0.00}], used as is", clamped));
        insSlices.Add(new($"{clamped:0.00} x {pack.InsuranceRate * 100m:0.##}%", l.Insurance));
        entries.Add(new("insurance", $"{pack.InsuranceRate * 100m:0.##}% of {clamped:0.00}", "rate x clamp(basic + allowances, min, cap)", insSlices, l.Insurance));
        l.Martyrs = Round(l.Gross * pack.MartyrsRate);
        entries.Add(new("martyrs", $"{pack.MartyrsRate * 100m:0.###}% x gross {l.Gross:0.00}", "martyrs fund rate x gross", null, l.Martyrs));
        var taxable = l.Gross - l.AbsenceDeduction - l.LateDeduction - l.Insurance - pack.AnnualExemption / 12m;
        l.Tax = Tax(taxable, pack);
        var annual = Math.Max(0, taxable) * 12m;
        var taxSlices = new List<TraceSlice> { new($"monthly taxable = gross - absence - late - insurance - exemption {pack.AnnualExemption / 12m:0.00} = {taxable:0.00}", taxable) };
        if (annual > 0)
        {
            decimal prev = 0;
            foreach (var (upTo, rate) in pack.TaxSlabs)
            {
                if (annual > prev)
                {
                    var slice = (Math.Min(annual, upTo) - prev) * rate;
                    taxSlices.Add(new($"{(prev / 12m):N0}-{(upTo == decimal.MaxValue ? "..." : (upTo / 12m).ToString("N0"))} monthly x {rate * 100m:0.###}% = {slice / 12m:0.00}/mo", slice));
                }
                prev = upTo;
            }
        }
        else taxSlices.Add(new("no taxable income", 0));
        entries.Add(new("tax", $"annual {annual:0.00} across brackets / 12", "annual brackets on (taxable x 12), divided by 12", taxSlices, l.Tax));
        l.AdvanceInstallment = Round(i.AdvanceInstallment);
        entries.Add(new("advance", $"installment {i.AdvanceInstallment:0.00}", "approved advance installments due this month", null, l.AdvanceInstallment));
        l.OtherDeduction = Round(i.OtherDeduction);
        entries.Add(new("other", $"other {i.OtherDeduction:0.00}", "fixed deduction components and manual deductions", null, l.OtherDeduction));
        l.TotalDeductions = l.LateDeduction + l.AbsenceDeduction + l.Insurance + l.Martyrs + l.Tax + l.AdvanceInstallment + l.OtherDeduction;
        l.Net = l.Gross - l.TotalDeductions;
        return new(pack.Country, pack.EffectiveFrom.ToString("yyyy-MM-dd"), entries);
    }
}
