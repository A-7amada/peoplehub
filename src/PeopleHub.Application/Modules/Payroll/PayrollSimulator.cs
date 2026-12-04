using PeopleHub.Domain.Entities;
using PeopleHub.Domain.Interfaces;
using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Attendance;

namespace PeopleHub.Application.Modules.Payroll;

public record SimulatorInput(int EmployeeId, int Year, int Month, decimal RaisePercent, decimal ExtraBonus, decimal ExtraUnpaidDays, decimal ExtraAllowance);
public record SimulatorResult(PayrollLine Before, PayrollTrace BeforeTrace, PayrollLine After, PayrollTrace AfterTrace, string PackLabel);

/// <summary>US-D1-004: what-if simulator. Uses the exact same calculator and pack as a real run (one code path) but never
/// touches a run, a line or any table: everything is computed in memory. HR/payroll only, off by default per tenant.
/// The output is an estimate, not legal advice.</summary>
public class PayrollSimulator(IRepository repo, ICurrentUser me, AuditService audit, AttendanceService attendance, AppClock clock)
{
    public const string EnableKey = "Payroll.SimulatorEnabled";

    public async Task<bool> EnabledAsync() =>
        (await repo.FirstOrDefaultAsync(repo.Query<AppSetting>().Where(x => x.Key == EnableKey)))?.Value == "true";

    void RequireAccess()
    {
        if (!me.Can(Perm.PayView)) throw new DomainException("err.forbidden");
    }

    public Task SetEnabledAsync(bool on) => repo.AtomicAsync(async () =>
    {
        if (!me.Can(Perm.AdmSettings)) throw new DomainException("err.forbidden");
        var row = await repo.FirstOrDefaultAsync(repo.Query<AppSetting>().Where(x => x.Key == EnableKey));
        if (row == null) { row = new() { Key = EnableKey }; repo.Add(row); }
        row.Value = on ? "true" : "false";
        audit.Log("Simulator", "Setting", EnableKey, on ? "what-if simulator enabled (HR/payroll roles; estimates only, not legal advice)" : "what-if simulator disabled");
        await repo.SaveAsync();
    });

    static void Validate(SimulatorInput i)
    {
        if (i.Year is < 2000 or > 9998 || i.Month is < 1 or > 12) throw new DomainException("err.required");
        if (i.RaisePercent is < -50m or > 100m) throw new DomainException("err.salary");
        if (i.ExtraBonus is < 0 or > 1000000 || decimal.Round(i.ExtraBonus, 2) != i.ExtraBonus) throw new DomainException("err.salary");
        if (i.ExtraAllowance is < 0 or > 1000000 || decimal.Round(i.ExtraAllowance, 2) != i.ExtraAllowance) throw new DomainException("err.salary");
        if (i.ExtraUnpaidDays is < 0 or > 30m || decimal.Round(i.ExtraUnpaidDays * 2, 0) != i.ExtraUnpaidDays * 2) throw new DomainException("err.required");
    }

    /// <summary>Form options: active employees and departments (id, code, name), same visibility as payroll pages.</summary>
    public async Task<(List<(int Id, string Code, string Name)> Employees, List<(int Id, string Name)> Departments)> OptionsAsync()
    {
        RequireAccess();
        var emps = await repo.ToListAsync(repo.Query<Employee>().Where(x => x.Status == EmployeeStatus.Active || x.Status == EmployeeStatus.OnLeave));
        var depts = await repo.ToListAsync(repo.Query<Department>());
        return (emps.OrderBy(x => x.Code).Select(x => (x.Id, x.Code, x.FullName + " / " + x.FullNameAr)).ToList(),
                depts.OrderBy(x => x.Name).Select(x => (x.Id, x.Name + " / " + x.NameAr)).ToList());
    }

    /// <summary>The same input assembly BuildLinesAsync uses for one employee, without writing anything.</summary>
    async Task<PayrollInput> CurrentInputAsync(Employee e, int year, int month)
    {
        var monthEnd = new DateTime(year, month, 1).AddMonths(1).AddDays(-1);
        var s = (await attendance.SummariesAsync([e], year, month))[e.Id];
        var comps = await repo.ToListAsync(repo.Query<EmployeeSalaryComponent>().Where(c => c.EmployeeId == e.Id));
        var allowances = comps.Where(c => c.Component != null && c.Component.Type == ComponentType.Earning).Sum(c => c.Amount);
        var fixedDed = comps.Where(c => c.Component != null && c.Component.Type == ComponentType.Deduction).Sum(c => c.Amount);
        var advances = await repo.ToListAsync(repo.Query<AdvanceRequest>().Where(a => a.EmployeeId == e.Id && a.Status == RequestStatus.Approved));
        var inst = advances.Where(a => a.DueIn(year, month)).Sum(a => a.InstallmentFor());
        var factor = PayrollService.PeriodFactor(await ProrateJoinAsync(), null, e.HireDate, year, month);
        var basic = factor == 1m ? e.BasicSalary : PayrollCalculator.Round(e.BasicSalary * factor);
        if (factor != 1m) allowances = PayrollCalculator.Round(allowances * factor);
        var mrows = await repo.ToListAsync(repo.Query<AppSetting>().Where(x => x.Key.StartsWith("Mission.")));
        var missionAllowance = PayrollCalculator.Round(s.MissionDays * MissionService.ParseRules(mrows).AllowancePerDay);
        return new(basic, allowances, 0, 0, s.DeductibleDays, s.LateMinutes, s.OvertimeWeightedHours, inst, fixedDed, s.MissionDays, missionAllowance);

        async Task<bool> ProrateJoinAsync() =>
            (await repo.FirstOrDefaultAsync(repo.Query<AppSetting>().Where(x => x.Key == PayrollService.ProrateKey)))?.Value == "true";
    }

    public async Task<SimulatorResult> RunAsync(SimulatorInput input) 
    {
        RequireAccess();
        if (!await EnabledAsync()) throw new DomainException("err.simulatorOff");
        Validate(input);
        var e = await repo.FirstOrDefaultAsync(repo.Query<Employee>().Where(x => x.Id == input.EmployeeId)) ?? throw new DomainException("err.notFound");
        var pack = PayrollCalculator.PackFor(input.Year, input.Month);
        var cur = await CurrentInputAsync(e, input.Year, input.Month);
        var before = new PayrollLine { EmployeeId = e.Id };
        var beforeTrace = PayrollCalculator.ApplyTraced(before, cur, pack);
        var after = new PayrollLine { EmployeeId = e.Id };
        var variant = cur with
        {
            Basic = PayrollCalculator.Round(cur.Basic * (1m + input.RaisePercent / 100m)),
            Allowances = PayrollCalculator.Round(cur.Allowances * (1m + input.RaisePercent / 100m)) + input.ExtraAllowance,
            Bonus = cur.Bonus + input.ExtraBonus,
            AbsentDays = cur.AbsentDays + input.ExtraUnpaidDays,
        };
        var afterTrace = PayrollCalculator.ApplyTraced(after, variant, pack);
        audit.Log("Simulate", "Payroll", $"{e.Code} {input.Year}-{input.Month:00}",
            $"what-if: raise {input.RaisePercent}%, bonus +{input.ExtraBonus:0.00}, unpaid days +{input.ExtraUnpaidDays:0.##}, allowance +{input.ExtraAllowance:0.00}; net {before.Net:0.00} -> {after.Net:0.00}; estimate only, not legal advice; nothing written");
        await repo.SaveAsync();
        return new(before, beforeTrace, after, afterTrace, $"{pack.Country} pack, effective {pack.EffectiveFrom:yyyy-MM-dd}");
    }

    /// <summary>US-D1-004 department mode: the net change summed over a department's active employees, same per-employee code path.</summary>
    public async Task<(int Count, decimal NetBefore, decimal NetAfter)> RunDepartmentAsync(int departmentId, int year, int month, decimal raisePercent)
    {
        RequireAccess();
        if (!await EnabledAsync()) throw new DomainException("err.simulatorOff");
        if (raisePercent is < -50m or > 100m) throw new DomainException("err.salary");
        var emps = await repo.ToListAsync(repo.Query<Employee>().Where(x => x.DepartmentId == departmentId && (x.Status == EmployeeStatus.Active || x.Status == EmployeeStatus.OnLeave)));
        var pack = PayrollCalculator.PackFor(year, month);
        decimal before = 0, after = 0;
        foreach (var e in emps)
        {
            var cur = await CurrentInputAsync(e, year, month);
            var b = new PayrollLine(); PayrollCalculator.ApplyTraced(b, cur, pack);
            var a = new PayrollLine(); PayrollCalculator.ApplyTraced(a, cur with { Basic = PayrollCalculator.Round(cur.Basic * (1m + raisePercent / 100m)) }, pack);
            before += b.Net; after += a.Net;
        }
        audit.Log("Simulate", "Payroll", $"dept {departmentId} {year}-{month:00}", $"what-if department raise {raisePercent}%: net {before:0.00} -> {after:0.00} over {emps.Count} employees; estimate only; nothing written");
        await repo.SaveAsync();
        return (emps.Count, before, after);
    }
}
