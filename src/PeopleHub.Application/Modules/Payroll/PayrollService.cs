using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using PeopleHub.Domain.Entities;
using PeopleHub.Domain.Interfaces;

using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Attendance;
namespace PeopleHub.Application.Modules.Payroll;

public class PayrollService(IRepository repo, ICurrentUser me, AuditService audit, NotificationService notify, AttendanceService attendance, AppClock clock)
{
    private async Task SnapshotAsync(PayrollRun run, string action)
    {
        var lines = await repo.ToListAsync(repo.Query<PayrollLine>().Where(l => l.RunId == run.Id).OrderBy(l => l.EmployeeId));
        // Explicit projection excludes live navigations and secret credentials.
        var payload = JsonSerializer.Serialize(new { run.Id, run.Year, run.Month, Status=run.Status.ToString(), Policy="EG-DEMO-2026-v1", Rules=new { PayrollCalculator.DaysPerMonth,PayrollCalculator.HoursPerDay,PayrollCalculator.InsuranceRate,PayrollCalculator.InsuranceMin,PayrollCalculator.InsuranceCap,PayrollCalculator.AnnualExemption,PayrollCalculator.MartyrsRate,AnnualBrackets="40000:0;55000:.10;70000:.15;200000:.20;400000:.225;600000:.25;above:.275" }, Lines=lines.Select(l=>new {l.EmployeeId,l.EmployeeCodeSnapshot,l.EmployeeNameSnapshot,l.EmployeeNameArSnapshot,l.DepartmentSnapshot,l.DepartmentArSnapshot,l.CostCenterSnapshot,l.BankSnapshot,l.IbanSnapshot,l.Basic,l.Allowances,l.FixedDeduction,l.AbsentDays,l.LateMinutes,l.OvertimeHours,l.Overtime,l.Bonus,l.Gross,l.LateDeduction,l.AbsenceDeduction,l.Insurance,l.Tax,l.Martyrs,l.AdvanceInstallment,l.OtherDeduction,l.TotalDeductions,l.Net,l.AdjustmentNote}) });
        run.CalculationVersion++;
        repo.Add(new PayrollCalculationSnapshot {RunId=run.Id,Version=run.CalculationVersion,Event=action,At=clock.UtcNow,Actor=me.Email,Payload=payload,Sha256=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)))});
    }
    public async Task<List<PayrollCalculationSnapshot>> SnapshotsAsync(int id)
    {
        Require(Perm.PayView);
        var rows=await repo.ToListAsync(repo.Query<PayrollCalculationSnapshot>().Where(x=>x.RunId==id).OrderByDescending(x=>x.Version));
        return rows.Select(x=>new PayrollCalculationSnapshot{Id=x.Id,RunId=x.RunId,Version=x.Version,Event=x.Event,PolicyVersion=x.PolicyVersion,At=x.At,Actor=x.Actor,Sha256=x.Sha256,Payload=""}).ToList();
    }
    public async Task<string> SnapshotFileAsync(int id)
    {
        Require(Perm.PayExport);Require(Perm.EmpBank);Require(Perm.EmpIdentity);
        var s=await repo.FirstOrDefaultAsync(repo.Query<PayrollCalculationSnapshot>().Where(x=>x.Id==id)) ?? throw new DomainException("err.notFound");
        audit.Log("Export","PayrollSnapshot",id,"calculation evidence exported");await repo.SaveAsync();
        return JsonSerializer.Serialize(new {s.Version,s.Event,s.PolicyVersion,s.At,s.Actor,s.Sha256,Calculation=JsonSerializer.Deserialize<JsonElement>(s.Payload)},new JsonSerializerOptions {WriteIndented=true});
    }
    private void Require(string perm) { if (!me.Can(perm)) throw new DomainException("err.forbidden"); }

    public async Task<List<PayrollRun>> RunsAsync()
    {
        Require(Perm.PayView);
        return await repo.ToListAsync(repo.Query<PayrollRun>().OrderByDescending(r => r.Year).ThenByDescending(r => r.Month));
    }

    public async Task<(PayrollRun Run, List<PayrollLine> Lines, List<ApprovalAction> History)> RunAsync(int id)
    {
        Require(Perm.PayView);
        var run = await repo.FirstOrDefaultAsync(repo.Query<PayrollRun>().Where(r => r.Id == id)) ?? throw new DomainException("err.notFound");
        var lines = await repo.ToListAsync(repo.Query<PayrollLine>().Where(l => l.RunId == id).OrderBy(l => l.EmployeeId));
        var hist = await repo.ToListAsync(repo.Query<ApprovalAction>().Where(a => a.Kind == "Payroll" && a.RequestId == id).OrderBy(a => a.At));
        return (run, lines.OrderBy(l => l.Employee?.Code).ToList(), hist);
    }

    public async Task<int> CreateAsync(int year,int month) {int id=0;await repo.AtomicAsync(async()=>id=await CreateCoreAsync(year,month));return id;}
    private async Task<int> CreateCoreAsync(int year, int month)
    {
        Require(Perm.PayPrepare);
        if (month is < 1 or > 12 || year < 2000 || year > 9998) throw new DomainException("err.dates");
        if (await repo.AnyAsync(repo.Query<PayrollRun>().Where(r => r.Year == year && r.Month == month))) throw new DomainException("err.runExists");
        var run = new PayrollRun { Year = year, Month = month, CreatedBy = me.Email, CreatedAt = clock.UtcNow };
        repo.Add(run);
        await repo.SaveAsync();
        await BuildLinesAsync(run, new Dictionary<int, (decimal Bonus, decimal Other, string? Note)>());
        repo.Add(new ApprovalAction { Kind = "Payroll", RequestId = run.Id, Actor = me.Email, Action = "Created", At = clock.UtcNow });
        audit.Log("Create", "PayrollRun", $"{year}-{month:00}", "run created from active employees, attendance and approved requests");
        await repo.SaveAsync();
        await SnapshotAsync(run,"Created"); await repo.SaveAsync();
        return run.Id;
    }

    private async Task BuildLinesAsync(PayrollRun run, Dictionary<int, (decimal Bonus, decimal Other, string? Note)> manual)
    {
        var monthEnd = new DateTime(run.Year, run.Month, 1).AddMonths(1).AddDays(-1);
        var emps = await repo.ToListAsync(repo.Query<Employee>().Where(e => (e.Status == EmployeeStatus.Active || e.Status == EmployeeStatus.OnLeave) && e.HireDate <= monthEnd));
        var prorateJoin = await ProrateJoiningAsync();
        // US-PH2-009 part 2: with the setting on, someone who left during this month is included for the days worked (month = 30 days). Exit date = the latest move to a final status.
        var prorateLeave = await ProrateLeavingAsync();
        var exits = new Dictionary<int, DateTime>();
        if (prorateLeave)
        {
            var monthStart = new DateTime(run.Year, run.Month, 1);
            var finals = await repo.ToListAsync(repo.Query<StatusHistory>().Where(h => h.To == EmployeeStatus.Terminated || h.To == EmployeeStatus.Resigned || h.To == EmployeeStatus.Retired));
            var gone = await repo.ToListAsync(repo.Query<Employee>().Where(e => (e.Status == EmployeeStatus.Terminated || e.Status == EmployeeStatus.Resigned || e.Status == EmployeeStatus.Retired) && e.HireDate <= monthEnd));
            foreach (var g in gone)
            {
                var last = finals.Where(h => h.EmployeeId == g.Id).OrderByDescending(h => h.At).ThenByDescending(h => h.Id).FirstOrDefault();
                if (last == null) continue;
                var exit = last.At.Date;
                if (exit < monthStart || exit > monthEnd) continue;
                exits[g.Id] = exit; emps.Add(g);
            }
        }
        var summaries = await attendance.SummariesAsync(emps, run.Year, run.Month);
        var missionAllowance = (await repo.ToListAsync(repo.Query<AppSetting>().Where(x => x.Key.StartsWith("Mission.")))) is var mrows ? MissionService.ParseRules(mrows).AllowancePerDay : 0m;
        var comps = await repo.ToListAsync(repo.Query<EmployeeSalaryComponent>());
        var advances = await repo.ToListAsync(repo.Query<AdvanceRequest>().Where(a => a.Status == RequestStatus.Approved));
        foreach (var e in emps)
        {
            var s = summaries[e.Id];
            var mine = comps.Where(c => c.EmployeeId == e.Id && c.Component != null).ToList();
            var allowances = mine.Where(c => c.Component!.Type == ComponentType.Earning).Sum(c => c.Amount);
            var fixedDed = mine.Where(c => c.Component!.Type == ComponentType.Deduction).Sum(c => c.Amount);
            var inst = advances.Where(a => a.EmployeeId == e.Id && a.DueIn(run.Year, run.Month)).Sum(a => a.InstallmentFor());
            var factor = PeriodFactor(prorateJoin, prorateLeave && exits.ContainsKey(e.Id) ? exits[e.Id] : null, e.HireDate, run.Year, run.Month);
            var basic = factor == 1m ? e.BasicSalary : PayrollCalculator.Round(e.BasicSalary * factor);
            if (factor != 1m) allowances = PayrollCalculator.Round(allowances * factor);
            manual.TryGetValue(e.Id, out var m);
            var line = new PayrollLine { RunId = run.Id, EmployeeId = e.Id, Employee = e, OvertimeHours = s.OvertimeWeightedHours, AdjustmentNote = m.Note, EmployeeCodeSnapshot=e.Code,EmployeeNameSnapshot=e.FullName,EmployeeNameArSnapshot=e.FullNameAr,DepartmentSnapshot=e.Department?.Name ?? "",DepartmentArSnapshot=e.Department?.NameAr ?? "",CostCenterSnapshot=e.Department?.CostCenter ?? "",BankSnapshot=e.BankName,IbanSnapshot=e.Iban,FixedDeduction=fixedDed };
            line.TraceJson = PayrollCalculator.ApplyTraced(line, new PayrollInput(basic, allowances, 0, m.Bonus, s.DeductibleDays, s.LateMinutes, s.OvertimeWeightedHours, inst, fixedDed + m.Other, s.MissionDays, PayrollCalculator.Round(s.MissionDays * missionAllowance)), PayrollCalculator.PackFor(run.Year, run.Month)).ToJson();
            repo.Add(line);
        }
    }

    public Task RecalculateAsync(int runId) => repo.AtomicAsync(()=>RecalculateCoreAsync(runId));
    private async Task RecalculateCoreAsync(int runId)
    {
        Require(Perm.PayPrepare);
        var run = await repo.FirstOrDefaultAsync(repo.Query<PayrollRun>().Where(r => r.Id == runId)) ?? throw new DomainException("err.notFound");
        if (run.Status != PayrollStatus.Draft) throw new DomainException("err.payrollState");
        var old = await repo.ToListAsync(repo.Query<PayrollLine>().Where(l => l.RunId == runId));
        var comps = await repo.ToListAsync(repo.Query<EmployeeSalaryComponent>());
        var manual = old.ToDictionary(l => l.EmployeeId, l => (l.Bonus, Math.Max(0,l.OtherDeduction - (string.IsNullOrEmpty(l.EmployeeCodeSnapshot)?comps.Where(c=>c.EmployeeId==l.EmployeeId && c.Component?.Type==ComponentType.Deduction).Sum(c=>c.Amount):l.FixedDeduction)), l.AdjustmentNote));
        await SnapshotAsync(run,"BeforeRecalculation");
        foreach (var l in old) repo.Remove(l);
        await repo.SaveAsync();
        await BuildLinesAsync(run, manual);
        await repo.SaveAsync(); await ValidateAppliedCorrectionsAsync(run.Id); await SnapshotAsync(run,"Recalculated");
        audit.Log("Recalculate", "PayrollRun", $"{run.Year}-{run.Month:00}", "lines rebuilt, manual adjustments kept");
        await repo.SaveAsync();
    }

    public Task AdjustLineAsync(int lineId, decimal bonus, decimal otherDeduction, string? note) => repo.AtomicAsync(()=>AdjustLineCoreAsync(lineId,bonus,otherDeduction,note));
    private async Task AdjustLineCoreAsync(int lineId, decimal bonus, decimal otherDeduction, string? note)
    {
        Require(Perm.PayPrepare);
        var l = await repo.FirstOrDefaultAsync(repo.Query<PayrollLine>().Where(x => x.Id == lineId)) ?? throw new DomainException("err.notFound");
        var run = await repo.FirstOrDefaultAsync(repo.Query<PayrollRun>().Where(r => r.Id == l.RunId)) ?? throw new DomainException("err.notFound");
        if (run.IsLocked || run.Status != PayrollStatus.Draft) throw new DomainException("err.payrollLocked");
        if (bonus < 0 || otherDeduction < 0 || bonus>100000000 || otherDeduction>100000000 || decimal.Round(bonus,2)!=bonus || decimal.Round(otherDeduction,2)!=otherDeduction) throw new DomainException("err.salary");
        var proposals=await repo.ToListAsync(repo.Query<PayrollAdjustment>().Where(x=>x.TargetRunId==run.Id&&x.EmployeeId==l.EmployeeId));
        var proposalIds=proposals.Select(x=>x.Id).ToArray();var appliedIds=(await repo.ToListAsync(repo.Query<PayrollAdjustmentEvent>().Where(x=>proposalIds.Contains(x.AdjustmentId)&&x.Action=="Applied"))).Select(x=>x.AdjustmentId).ToHashSet();
        // Manual totals may change, but cannot erase independently approved, explicitly applied amounts.
        if(bonus<proposals.Where(x=>appliedIds.Contains(x.Id)&&x.Kind=="Earning").Sum(x=>x.Amount)||otherDeduction<proposals.Where(x=>appliedIds.Contains(x.Id)&&x.Kind=="Deduction").Sum(x=>x.Amount))throw new DomainException("err.pendingCorrection");
        if (string.IsNullOrWhiteSpace(note)) throw new DomainException("err.reasonRequired");
        var fixedDed = string.IsNullOrEmpty(l.EmployeeCodeSnapshot) ? (await repo.ToListAsync(repo.Query<EmployeeSalaryComponent>().Where(c=>c.EmployeeId==l.EmployeeId))).Where(c=>c.Component?.Type==ComponentType.Deduction).Sum(c=>c.Amount) : l.FixedDeduction;
        var before = $"bonus {l.Bonus}, other {l.OtherDeduction}, net {l.Net}";
        l.TraceJson = PayrollCalculator.ApplyTraced(l, new PayrollInput(l.Basic, l.Allowances, 0, bonus, l.AbsentDays, l.LateMinutes, l.OvertimeHours, l.AdvanceInstallment, fixedDed + otherDeduction, l.MissionDays, l.MissionAllowance), PayrollCalculator.PackFor(run.Year, run.Month)).ToJson();
        l.AdjustmentNote = note.Trim();
        await repo.SaveAsync(); await SnapshotAsync(run,"Adjusted");
        audit.Log("Adjust", "PayrollLine", lineId, $"{before} -> bonus {bonus}, other {otherDeduction}, net {l.Net}; {note}");
        await repo.SaveAsync();
    }

    private async Task ValidateAppliedCorrectionsAsync(int runId)
    {
        var proposals=await repo.ToListAsync(repo.Query<PayrollAdjustment>().Where(x=>x.TargetRunId==runId));
        var ids=proposals.Select(x=>x.Id).ToArray();var applied=(await repo.ToListAsync(repo.Query<PayrollAdjustmentEvent>().Where(x=>ids.Contains(x.AdjustmentId)&&x.Action=="Applied"))).Select(x=>x.AdjustmentId).ToHashSet();
        var lines=await repo.ToListAsync(repo.Query<PayrollLine>().Where(x=>x.RunId==runId));
        foreach(var group in proposals.Where(x=>applied.Contains(x.Id)).GroupBy(x=>x.EmployeeId))
        {
            var line=lines.SingleOrDefault(x=>x.EmployeeId==group.Key);
            if(line==null||line.Bonus<group.Where(x=>x.Kind=="Earning").Sum(x=>x.Amount)||line.OtherDeduction-line.FixedDeduction<group.Where(x=>x.Kind=="Deduction").Sum(x=>x.Amount))throw new DomainException("err.pendingCorrection");
        }
    }

    private async Task<PayrollRun> LoadRunAsync(int id) =>
        await repo.FirstOrDefaultAsync(repo.Query<PayrollRun>().Where(r => r.Id == id)) ?? throw new DomainException("err.notFound");

    private void Trail(PayrollRun r, string action, string? comment = null)
    {
        repo.Add(new ApprovalAction { Kind = "Payroll", RequestId = r.Id, Actor = me.Email, Action = action, Comment = comment, At = clock.UtcNow });
        audit.Log(action, "PayrollRun", $"{r.Year}-{r.Month:00}", comment ?? "");
    }

    public async Task ReviewAsync(int id)
    {
        Require(Perm.PayHr);
        var r = await LoadRunAsync(id);
        var corrections=await repo.ToListAsync(repo.Query<PayrollAdjustment>().Where(x=>x.TargetRunId==id));
        var correctionIds=corrections.Select(x=>x.Id).ToArray();var correctionEvents=await repo.ToListAsync(repo.Query<PayrollAdjustmentEvent>().Where(x=>correctionIds.Contains(x.AdjustmentId)));
        if(corrections.Any(x=>!correctionEvents.Any(e=>e.AdjustmentId==x.Id&&(e.Action=="Applied"||e.Action=="Rejected"||e.Action=="Cancelled"))))throw new DomainException("err.pendingCorrection");
        await ValidateAppliedCorrectionsAsync(id);
        r.Review(); Trail(r, "HRReviewed");
        await notify.NotifyPermAsync(Perm.PayFinance, "notif.payrollPending", $"{r.Year}-{r.Month:00}", $"/Payroll/Run/{id}");
        await repo.SaveAsync();
    }

    public const string ProrateKey = "Payroll.ProrateJoiningMonth";
    /// <summary>US-PH2-009 optional proration of basic and fixed allowances for an employee hired during the month: calendar days from the hire date to month end, over 30, never above 1. Default off (full amount, the previous behaviour). Leavers' final month is not built. Illustrative, not reviewed by a payroll specialist.</summary>
    public async Task<bool> ProrateJoiningAsync() => (await repo.FirstOrDefaultAsync(repo.Query<AppSetting>().Where(x => x.Key == ProrateKey)))?.Value == "true";
    public static decimal JoiningFactor(bool on, DateTime hire, int year, int month)
    {
        if (!on || hire.Year != year || hire.Month != month || hire.Day == 1) return 1m;
        var end = new DateTime(year, month, 1).AddMonths(1).AddDays(-1);
        return Math.Min(1m, ((end - hire.Date).Days + 1) / PayrollCalculator.DaysPerMonth);
    }
    public const string ProrateLeaveKey = "Payroll.ProrateLeavingMonth";
    /// <summary>US-PH2-009 part 2, optional: an employee who left during the month is paid for the calendar days from the month start (or hire date) to the exit date, over 30, never above 1. Default off (previous behaviour). Illustrative, not legally validated.</summary>
    public async Task<bool> ProrateLeavingAsync() => (await repo.FirstOrDefaultAsync(repo.Query<AppSetting>().Where(x => x.Key == ProrateLeaveKey)))?.Value == "true";
    /// <summary>Combined factor for a hire and/or exit inside the run month. A full month (start of month to month end) is always 1, so a last-day exit pays 30/30.</summary>
    public static decimal PeriodFactor(bool prorateJoin, DateTime? exit, DateTime hire, int year, int month)
    {
        var first = new DateTime(year, month, 1); var last = first.AddMonths(1).AddDays(-1);
        var start = prorateJoin && hire.Year == year && hire.Month == month ? hire.Date : first;
        var end = exit.HasValue && exit.Value.Year == year && exit.Value.Month == month ? exit.Value.Date : last;
        if (start == first && end == last) return 1m;
        if (end < start) return 0m;
        return Math.Min(1m, ((end - start).Days + 1) / PayrollCalculator.DaysPerMonth);
    }
    public Task SetProrateLeavingAsync(bool on) => repo.AtomicAsync(async () =>
    {
        if (!me.Can(Perm.AdmSettings)) throw new DomainException("err.forbidden");
        var row = await repo.FirstOrDefaultAsync(repo.Query<AppSetting>().Where(x => x.Key == ProrateLeaveKey));
        if (row == null) { row = new() { Key = ProrateLeaveKey }; repo.Add(row); }
        row.Value = on ? "true" : "false";
        audit.Log("PayrollProrateLeaving", "Setting", ProrateLeaveKey, on ? "On: an employee who left during the month is included and paid basic and fixed allowances for the calendar days from the month start (or hire date) to the exit date, over 30; applies to runs built or recalculated after this change. Illustrative, not legally validated" : "Off: the previous behaviour (only employees active or on leave at the build are included)");
        await repo.SaveAsync();
    });

    public Task SetProrateJoiningAsync(bool on) => repo.AtomicAsync(async () =>
    {
        if (!me.Can(Perm.AdmSettings)) throw new DomainException("err.forbidden");
        var row = await repo.FirstOrDefaultAsync(repo.Query<AppSetting>().Where(x => x.Key == ProrateKey));
        if (row == null) { row = new() { Key = ProrateKey }; repo.Add(row); }
        row.Value = on ? "true" : "false";
        audit.Log("PayrollProrateJoining", "Setting", ProrateKey, on ? "On: basic and fixed allowances of a mid-month hire are paid for calendar days from the hire date, over 30; applies to runs built or recalculated after this change" : "Off: full amounts for a mid-month hire; applies to runs built or recalculated after this change");
        await repo.SaveAsync();
    });

    public const string DistinctKey = "Payroll.DistinctApprovers";
    /// <summary>US-PH1-009 optional strict separation: when on, the Finance approver must differ from the HR reviewer, and the finalizer from both. Default off (the preparer rules always apply). Illustrative, not independently reviewed.</summary>
    public async Task<bool> DistinctApproversAsync() => (await repo.FirstOrDefaultAsync(repo.Query<AppSetting>().Where(x => x.Key == DistinctKey)))?.Value == "true";
    public Task SetDistinctApproversAsync(bool on, string? reason = null) => repo.AtomicAsync(async () =>
    {
        if (!me.Can(Perm.AdmSettings)) throw new DomainException("err.forbidden");
        reason = reason?.Trim();
        // US-PH1-009: turning the separation OFF is an audited override and needs a reason.
        if (!on && (reason is null || reason.Length is < 3 or > 500)) throw new DomainException("err.tenantReason");
        var row = await repo.FirstOrDefaultAsync(repo.Query<AppSetting>().Where(x => x.Key == DistinctKey));
        if (row == null) { row = new() { Key = DistinctKey }; repo.Add(row); }
        row.Value = on ? "true" : "false";
        audit.Log("PayrollDistinctApprovers", "Setting", DistinctKey, on ? "On: HR reviewer, Finance approver and finalizer must be different people; applies to approvals made after this change" : "Off (override, reason: " + reason + "): only the preparer is kept apart from approval; applies to approvals made after this change");
        await repo.SaveAsync();
    });
    private async Task RequireDistinctAsync(PayrollRun r, params string[] earlier)
    {
        if (!await DistinctApproversAsync()) return;
        var trail = await repo.ToListAsync(repo.Query<ApprovalAction>().Where(x => x.Kind == "Payroll" && x.RequestId == r.Id));
        foreach (var a in earlier)
        {
            var last = trail.Where(x => x.Action == a).OrderByDescending(x => x.At).ThenByDescending(x => x.Id).FirstOrDefault();
            if (last != null && string.Equals(last.Actor, me.Email, StringComparison.OrdinalIgnoreCase)) throw new DomainException("err.payrollDistinct");
        }
    }

    public async Task FinanceApproveAsync(int id)
    {
        Require(Perm.PayFinance);
        var r = await LoadRunAsync(id);
        // Owner decision 2026-11-26: the preparer cannot approve at Finance either (not only at Finalize).
        if (string.Equals(r.CreatedBy, me.Email, StringComparison.OrdinalIgnoreCase)) throw new DomainException("err.payrollSelfFinance");
        await RequireDistinctAsync(r, "HRReviewed");
        r.FinanceApprove(); Trail(r, "FinanceApproved");
        await notify.NotifyPermAsync(Perm.PayFinalize, "notif.payrollPending", $"{r.Year}-{r.Month:00}", $"/Payroll/Run/{id}");
        await repo.SaveAsync();
    }

    public Task FinalizeAsync(int id) => repo.AtomicAsync(()=>FinalizeCoreAsync(id));
    private async Task FinalizeCoreAsync(int id)
    {
        Require(Perm.PayFinalize);
        var r = await LoadRunAsync(id);
        if (string.Equals(r.CreatedBy,me.Email,StringComparison.OrdinalIgnoreCase)) throw new DomainException("err.payrollSelfFinal");
        await RequireDistinctAsync(r, "HRReviewed", "FinanceApproved");
        r.Finalize(); r.FinalizedBy=me.Email;
        await SnapshotAsync(r,"Finalized");
        var lines = await repo.ToListAsync(repo.Query<PayrollLine>().Where(l => l.RunId == id));
        var advances = await repo.ToListAsync(repo.Query<AdvanceRequest>().Where(a => a.Status == RequestStatus.Approved));
        foreach (var l in lines.Where(l => !r.AdvancesApplied && l.AdvanceInstallment > 0))
        {
            var left = l.AdvanceInstallment;
            foreach (var a in advances.Where(a => a.EmployeeId == l.EmployeeId && a.DueIn(r.Year, r.Month)).OrderBy(a => a.CreatedAt))
            {
                var take = Math.Min(a.InstallmentFor(), left);
                a.Paid += take; left -= take;
                if (left <= 0) break;
            }
        }
        r.AdvancesApplied=true;
        foreach (var l in lines) await notify.NotifyEmployeeAsync(l.EmployeeId, "notif.payslip", $"{r.Year}-{r.Month:00}", "/Payroll/MySlips");
        Trail(r, "Finalized", "run closed and locked");
        await repo.SaveAsync();
    }

    public async Task MarkPaidAsync(int id)
    {
        Require(Perm.PayPrepare);
        var r = await LoadRunAsync(id); r.MarkPaid(clock.UtcNow); Trail(r, "Paid");
        await repo.SaveAsync();
    }

    public async Task SendBackAsync(int id, string? reason)
    {
        Require(Perm.PaySendBack);
        var r = await LoadRunAsync(id); r.SendBack(reason); Trail(r, "SentBack", reason);
        await repo.SaveAsync();
    }

    public async Task ReopenAsync(int id, string? reason)
    {
        Require(Perm.PayReopen);
        var r = await LoadRunAsync(id);
        throw new DomainException("err.payrollImmutable");
    }

    public async Task<string> BankFileAsync(int id)
    {
        Require(Perm.PayExport);Require(Perm.EmpBank);
        var (run, lines, _) = await RunAsync(id);
        if (!run.IsLocked) throw new DomainException("err.payrollState");
        var sb = new StringBuilder("Code,Name,Bank,IBAN,Net,Currency\n");
        foreach (var l in lines)
            sb.AppendLine(string.Join(',', Csv(string.IsNullOrEmpty(l.EmployeeCodeSnapshot)?l.Employee!.Code:l.EmployeeCodeSnapshot), Csv(string.IsNullOrEmpty(l.EmployeeNameSnapshot)?l.Employee!.FullName:l.EmployeeNameSnapshot), Csv(string.IsNullOrEmpty(l.EmployeeCodeSnapshot)?l.Employee!.BankName:l.BankSnapshot), Csv(string.IsNullOrEmpty(l.EmployeeCodeSnapshot)?l.Employee!.Iban:l.IbanSnapshot), l.Net.ToString("0.00", CultureInfo.InvariantCulture), "EGP"));
        audit.Log("Export", "PayrollRun", $"{run.Year}-{run.Month:00}", "bank transfer file generated");
        await repo.SaveAsync();
        return sb.ToString();
    }

    public static string Csv(string? v) => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"";

    public async Task<List<(PayrollRun Run, PayrollLine Line)>> MySlipsAsync()
    {
        var me2 = me.EmployeeId ?? -1;
        var lines = await repo.ToListAsync(repo.Query<PayrollLine>().Where(l => l.EmployeeId == me2));
        var runs = (await repo.ToListAsync(repo.Query<PayrollRun>().Where(r => r.Status == PayrollStatus.Finalized || r.Status == PayrollStatus.Paid))).ToDictionary(r => r.Id);
        return lines.Where(l => runs.ContainsKey(l.RunId)).Select(l => (runs[l.RunId], l)).OrderByDescending(x => x.Item1.Year).ThenByDescending(x => x.Item1.Month).ToList();
    }

    public async Task<(PayrollRun Run, PayrollLine Line)> SlipAsync(int lineId)
    {
        var l = await repo.FirstOrDefaultAsync(repo.Query<PayrollLine>().Where(x => x.Id == lineId)) ?? throw new DomainException("err.notFound");
        var r = await LoadRunAsync(l.RunId);
        var own = l.EmployeeId == me.EmployeeId;
        if (!own && !me.Can(Perm.PaySlips)) throw new DomainException("err.forbidden");
        if (own && !r.IsLocked) throw new DomainException("err.forbidden");
        return (r, l);
    }

    /// <summary>US-D1-002: the line of the latest earlier finalized/paid run for the same employee, for the "compared with last month" block. Null when there is none.</summary>
    public async Task<(PayrollRun Run, PayrollLine Line)?> PreviousSlipAsync(PayrollRun run, PayrollLine line)
    {
        var prev = (await repo.ToListAsync(repo.Query<PayrollRun>().Where(r => r.Status == PayrollStatus.Finalized || r.Status == PayrollStatus.Paid)))
            .Where(r => r.Year * 12 + r.Month < run.Year * 12 + run.Month).OrderByDescending(r => r.Year * 12 + r.Month).ThenByDescending(r => r.Id).FirstOrDefault();
        if (prev == null) return null;
        var l = await repo.FirstOrDefaultAsync(repo.Query<PayrollLine>().Where(x => x.RunId == prev.Id && x.EmployeeId == line.EmployeeId));
        return l == null ? null : (prev, l);
    }
}
