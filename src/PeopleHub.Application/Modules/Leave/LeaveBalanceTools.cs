using PeopleHub.Domain.Entities;
using PeopleHub.Domain.Interfaces;
using PeopleHub.Application.Common;
namespace PeopleHub.Application.Modules.Leave;
/// <summary>US-PH2-003: balance breakdown, balances approaching carry-forward expiry, and controlled retroactive recalculation. Illustrative defaults, not legally validated.</summary>
public class LeaveBalanceTools(IRepository repo, ICurrentUser me, AuditService audit, AppClock clock)
{
    /// <summary>Default warning window for carried days about to lapse: engineer default, fixed in code, owner can change.</summary>
    public const int WarnDays = 60;
    void Guard() { if (!me.Can(Perm.LeaveAdmin)) throw new DomainException("err.forbidden"); }

    public record Breakdown(LeaveType Type, decimal Entitled, decimal Carried, decimal Used, decimal Remaining, decimal CarryAtRisk, DateTime? CarryExpiresOn);

    /// <summary>When the carried part of the year's balance lapses: 1 January plus the policy's expiry months. Null when the policy is off or never lapses.</summary>
    public static DateTime? ExpiryDate(LeavePolicy? p, int year) => p is { Enabled: true, CarryExpiryMonths: > 0 } ? new DateTime(year, 1, 1).AddMonths(p.CarryExpiryMonths) : null;

    /// <summary>Carried days not yet used (used days consume carried days first), the part that lapses.</summary>
    public static decimal AtRisk(decimal carried, decimal used) => Math.Max(0, carried - Math.Max(0, used));

    static Breakdown Row(LeaveBalance b, LeaveType t, LeavePolicy? p) => new(t, b.Entitled, b.CarriedOver, b.Used, b.Remaining, ExpiryDate(p, b.Year) is null ? 0 : AtRisk(b.CarriedOver, b.Used), ExpiryDate(p, b.Year));

    /// <summary>The employee's own balances (or anyone's for LeaveEvidence holders) split into entitled, carried, used, remaining and the carried part that will lapse. Read only.</summary>
    public async Task<List<Breakdown>> BreakdownAsync(int employeeId, int year)
    {
        if (me.EmployeeId != employeeId && !me.Can(Perm.LeaveEvidence) && !me.Can(Perm.LeaveAdmin)) throw new DomainException("err.forbidden");
        var types = await repo.ToListAsync(repo.Query<LeaveType>().Where(t => t.DeductsBalance).OrderBy(t => t.Id));
        var bals = await repo.ToListAsync(repo.Query<LeaveBalance>().Where(b => b.EmployeeId == employeeId && b.Year == year));
        var pols = await repo.ToListAsync(repo.Query<LeavePolicy>());
        return bals.Join(types, b => b.LeaveTypeId, t => t.Id, (b, t) => Row(b, t, pols.FirstOrDefault(p => p.LeaveTypeId == t.Id))).OrderBy(r => r.Type.Id).ToList();
    }

    public record Expiring(Employee Employee, LeaveType Type, decimal AtRisk, DateTime ExpiresOn, int DaysLeft);

    /// <summary>HR list: current-year balances whose carried days lapse within the window and are still unused. Read only.</summary>
    public async Task<List<Expiring>> ExpiringAsync(int withinDays = WarnDays)
    {
        Guard();
        if (withinDays is < 1 or > 366) throw new DomainException("err.required");
        var today = clock.Today.Date; var year = today.Year;
        var types = (await repo.ToListAsync(repo.Query<LeaveType>())).ToDictionary(t => t.Id);
        var pols = await repo.ToListAsync(repo.Query<LeavePolicy>());
        var emps = (await repo.ToListAsync(repo.Query<Employee>())).Where(e => e.IsWorking).ToDictionary(e => e.Id);
        var bals = await repo.ToListAsync(repo.Query<LeaveBalance>().Where(b => b.Year == year && b.CarriedOver > 0));
        var list = new List<Expiring>();
        foreach (var b in bals)
        {
            if (!emps.TryGetValue(b.EmployeeId, out var e) || !types.TryGetValue(b.LeaveTypeId, out var t)) continue;
            var exp = ExpiryDate(pols.FirstOrDefault(p => p.LeaveTypeId == b.LeaveTypeId), year);
            var risk = AtRisk(b.CarriedOver, b.Used);
            if (exp == null || risk <= 0 || exp.Value.Date < today || (exp.Value.Date - today).Days > withinDays) continue;
            list.Add(new Expiring(e, t, risk, exp.Value.Date, (exp.Value.Date - today).Days));
        }
        return list.OrderBy(x => x.ExpiresOn).ThenBy(x => x.Employee.Code).ToList();
    }

    public record RecalcRow(Employee Employee, decimal Current, decimal Target, bool Skipped, string? SkipReason);

    /// <summary>Retroactive policy change. apply=false is a preview that changes nothing. apply=true needs a reason, rewrites Entitled on existing balances of the chosen year to what the saved policy gives now, writes one Adjustment transaction per change and audits the run. A change that would leave less than the days already used is skipped, never forced. Policy off or no policy: nothing to recalculate.</summary>
    public async Task<(LeaveType Type, List<RecalcRow> Rows)> RecalcAsync(int typeId, int year, bool apply, string? reason)
    {
        (LeaveType Type, List<RecalcRow> Rows) result = default!;
        await repo.AtomicAsync(async () => result = await RecalcCoreAsync(typeId, year, apply, reason));
        return result;
    }

    async Task<(LeaveType Type, List<RecalcRow> Rows)> RecalcCoreAsync(int typeId, int year, bool apply, string? reason)
    {
        Guard();
        var today = clock.Today.Date;
        if (year < today.Year - 2 || year > today.Year) throw new DomainException("err.required");
        if (apply && string.IsNullOrWhiteSpace(reason)) throw new DomainException("err.reasonRequired");
        var type = await repo.FirstOrDefaultAsync(repo.Query<LeaveType>().Where(t => t.Id == typeId)) ?? throw new DomainException("err.notFound");
        var pol = await repo.FirstOrDefaultAsync(repo.Query<LeavePolicy>().Where(p => p.LeaveTypeId == typeId && p.Enabled)) ?? throw new DomainException("err.required");
        var tiers = await repo.ToListAsync(repo.Query<LeaveEntitlementTier>().Where(t => t.LeaveTypeId == typeId));
        var titles = (await repo.ToListAsync(repo.Query<JobTitle>())).ToDictionary(t => t.Id, t => t.Grade);
        var emps = (await repo.ToListAsync(repo.Query<Employee>())).Where(e => e.IsWorking).ToDictionary(e => e.Id);
        var bals = (await repo.ToListAsync(repo.Query<LeaveBalance>().Where(b => b.LeaveTypeId == typeId && b.Year == year))).Where(b => emps.ContainsKey(b.EmployeeId)).OrderBy(b => emps[b.EmployeeId].Code).ToList();
        var asOf = year < today.Year ? new DateTime(year, 12, 31) : today;
        var rows = new List<RecalcRow>(); var changed = 0;
        foreach (var b in bals)
        {
            var e = emps[b.EmployeeId];
            var who = new LeavePolicyRules.Who(LeavePolicyRules.GroupEligible(pol, (int)e.EmploymentType, titles.GetValueOrDefault(e.JobTitleId), e.BranchId), null, false);
            var target = pol.Accrual == "Monthly" ? LeavePolicyRules.MonthlyAccrued(pol, tiers, type.DefaultDays, e.HireDate, e.BirthDate, asOf, who) : LeavePolicyRules.OpeningDays(pol, tiers, type.DefaultDays, e.HireDate, e.BirthDate, year, who);
            if (target == null || target.Value == b.Entitled) continue;
            if (target.Value + b.CarriedOver < b.Used) { rows.Add(new(e, b.Entitled, target.Value, true, "below used days")); continue; }
            rows.Add(new(e, b.Entitled, target.Value, false, null));
            if (!apply) continue;
            repo.Add(new LeaveTransaction { EmployeeId = b.EmployeeId, LeaveTypeId = typeId, Year = year, Delta = target.Value - b.Entitled, Kind = "Adjustment", Reason = "Retroactive policy recalculation: " + reason!.Trim(), Actor = me.Email, At = clock.UtcNow });
            b.Entitled = target.Value; changed++;
        }
        if (apply)
        {
            audit.Log("Recalculate", "LeaveType", type.Code, $"year {year}: {changed} balances changed, {rows.Count(r => r.Skipped)} skipped; reason: {reason!.Trim()}; illustrative, not legally validated");
            await repo.SaveAsync();
        }
        return (type, rows);
    }
}
