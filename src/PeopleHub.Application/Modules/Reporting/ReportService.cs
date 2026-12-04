using System.Globalization;
using System.Text;
using PeopleHub.Domain.Entities;
using PeopleHub.Domain.Interfaces;

using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Attendance;
using PeopleHub.Application.Modules.Employees;
using PeopleHub.Application.Modules.Leave;
using PeopleHub.Application.Modules.Requests;
namespace PeopleHub.Application.Modules.Reporting;

public record Kpi(string Key, string Value, string? Sub = null, string Tone = "");
public record ChartItem(string Label, string LabelAr, decimal Value);
public record DashboardData(List<Kpi> Kpis, List<ChartItem> ByDepartment, List<ChartItem> Attendance7Days, List<ChartItem> PayrollTrend,
    List<ChartItem> ByStatus, List<(Contract Contract, Employee Employee)> Expiring, int Pending, List<Employee> NewHires, bool CompanyWide);

public record ReportTable(string Key, List<string> Columns, List<List<string>> Rows);

public class ReportService(IRepository repo, AccessScope scope, ICurrentUser me, AttendanceService attendance, ApprovalService approvals,
    EmployeeService employees, LeaveService leave, AppClock clock)
{
    private const string Money = "N2";
    private static string F(decimal v) => v.ToString(Money, CultureInfo.InvariantCulture);

    public async Task<DashboardData> DashboardAsync()
    {
        var ids = await scope.VisibleEmployeeIdsAsync();
        var all = await repo.ToListAsync(repo.Query<Employee>());
        var vis = all.Where(e => ids == null || ids.Contains(e.Id)).ToList();
        var working = vis.Where(e => e.IsWorking).ToList();
        var today = clock.Today;
        var onLeave = (await leave.OnLeaveAsync(today)).Count(x => ids == null || ids.Contains(x.Employee.Id));
        var recsToday = await repo.ToListAsync(repo.Query<AttendanceRecord>().Where(r => r.Date == today));
        var present = recsToday.Count(r => r.Status != AttendanceStatus.Absent && (ids == null || ids.Contains(r.EmployeeId)));
        // MIS-003: employees on an approved whole-day mission today are present even with no punch.
        if (!AttendanceCalculator.IsWeekend(today))
        {
            var onMission = (await repo.ToListAsync(repo.Query<MissionRequest>().Where(m => m.Status == RequestStatus.Approved && m.PartOfDay == null && m.StartDate <= today && m.EndDate >= today))).Select(m => m.EmployeeId).Where(id => ids == null || ids.Contains(id)).Distinct();
            present += onMission.Count(id => !recsToday.Any(r => r.EmployeeId == id && r.Status != AttendanceStatus.Absent));
        }
        var late = recsToday.Count(r => r.Status == AttendanceStatus.Late && (ids == null || ids.Contains(r.EmployeeId)));
        // US-RW-006: approved remote days today within the viewer's scope.
        var remoteToday = (await repo.ToListAsync(repo.Query<RemoteWorkDay>().Where(x => !x.Cancelled && x.Date == today && x.Request!.Status == RequestStatus.Approved).Select(x => x.Request!.EmployeeId)))
            .Where(id => ids == null || ids.Contains(id)).Distinct().Count();
        var pending = await approvals.PendingForMeAsync();
        var company = ids == null;

        var kpis = new List<Kpi>
        {
            new("dash.headcount", working.Count.ToString(), $"{vis.Count - working.Count}", "blue"),
            new("dash.presentToday", AttendanceCalculator.IsWeekend(today) ? "–" : present.ToString(), late > 0 ? $"{late}" : null, "green"),
            new("dash.onLeave", onLeave.ToString(), null, "amber"),
            new("dash.remoteToday", remoteToday.ToString(), null, "violet"),
            new("dash.pending", pending.ToString(), null, "violet"),
        };

        var depts = await repo.ToListAsync(repo.Query<Department>());
        var byDept = working.GroupBy(e => e.DepartmentId).Select(g => { var d = depts.First(x => x.Id == g.Key); return new ChartItem(d.Name, d.NameAr, g.Count()); })
            .OrderByDescending(c => c.Value).Take(8).ToList();
        var byStatus = vis.GroupBy(e => e.Status).Select(g => new ChartItem(g.Key.ToString(), g.Key.ToString(), g.Count())).ToList();

        // attendance over the last 7 working days, % present
        var trend = new List<ChartItem>();
        var days = Enumerable.Range(0, 14).Select(i => today.AddDays(-i)).Where(d => !AttendanceCalculator.IsWeekend(d) && d < today).Take(7).Reverse().ToList();
        var recs = await repo.ToListAsync(repo.Query<AttendanceRecord>().Where(r => r.Date >= days.First() && r.Date < today));
        foreach (var d in days)
        {
            var n = working.Count(e => e.HireDate <= d);
            var p = recs.Count(r => r.Date == d && r.Status != AttendanceStatus.Absent && (ids == null || ids.Contains(r.EmployeeId)));
            trend.Add(new ChartItem(d.ToString("dd/MM"), d.ToString("dd/MM"), n == 0 ? 0 : Math.Round(100m * p / n)));
        }

        var payTrend = new List<ChartItem>();
        if (me.Can(Perm.ReportsFin))
        {
            var runs = (await repo.ToListAsync(repo.Query<PayrollRun>())).OrderBy(r => r.Year).ThenBy(r => r.Month).TakeLast(6).ToList();
            var lines = await repo.ToListAsync(repo.Query<PayrollLine>());
            foreach (var r in runs) payTrend.Add(new ChartItem($"{r.Year}-{r.Month:00}", $"{r.Year}-{r.Month:00}", lines.Where(l => l.RunId == r.Id).Sum(l => l.Gross)));
            var total = working.Sum(e => e.BasicSalary);
            kpis.Add(new("dash.payroll", total.ToString("N0", CultureInfo.InvariantCulture), null, "rose"));
        }

        var expiring = me.Can(Perm.EmpManage) ? await employees.ExpiringContractsAsync(60) : [];
        var hires = working.OrderByDescending(e => e.HireDate).Take(4).Select(e=>new Employee{Id=e.Id,Code=e.Code,FullName=e.FullName,FullNameAr=e.FullNameAr,HireDate=e.HireDate,JobTitleId=e.JobTitleId,JobTitle=e.JobTitle==null?null:new JobTitle{Id=e.JobTitle.Id,Name=e.JobTitle.Name,NameAr=e.JobTitle.NameAr}}).ToList();
        return new DashboardData(kpis, byDept, trend, payTrend, byStatus, expiring, pending, hires, company);
    }

    public static readonly string[] ReportKeys = ["executive", "employees", "attendance", "leave", "payroll", "turnover", "headcount", "payrolltrend", "approvalstats", "documentexpiry", "movements", "attendanceexceptions", "overtime", "pipeline", "workflowsla", "rejectionreasons"];

    public async Task<ReportTable> BuildAsync(string key, int year, int month)
    {
        if (!me.Can(Perm.Reports)) throw new DomainException("err.forbidden");
        if (!ReportKeys.Contains(key) || year < 1900 || year > 9998 || month < 1 || month > 12) throw new DomainException("err.required");
        var ids = await scope.VisibleEmployeeIdsAsync();
        var emps = (await repo.ToListAsync(repo.Query<Employee>().OrderBy(e => e.Code))).Where(e => ids == null || ids.Contains(e.Id)).ToList();
        switch (key)
        {
            case "employees":
                return new("employees", ["Code", "Name", "Department", "Title", "Branch", "Status", "Hire date", "Manager"],
                    emps.Select(e => new List<string> { e.Code, e.FullName, e.Department?.Name ?? "", e.JobTitle?.Name ?? "", e.Branch?.Name ?? "", e.Status.ToString(),
                        e.HireDate.ToString("yyyy-MM-dd"), emps.FirstOrDefault(m => m.Id == e.ManagerId)?.FullName ?? "" }).ToList());
            case "attendance":
                var w = emps.Where(e => e.IsWorking).ToList();
                var s = await attendance.SummariesAsync(w, year, month);
                return new("attendance", ["Code", "Name", "Working days", "Present", "Late (count)", "Late (min)", "Absent", "Excused", "Leave days", "Overtime h", "Mission days", "Remote days"],
                    w.Select(e => { var x = s[e.Id]; return new List<string> { e.Code, e.FullName, x.WorkingDays.ToString(), x.PresentDays.ToString(), x.LateCount.ToString(), x.LateMinutes.ToString(),
                        x.AbsentDays.ToString(), x.ExcusedAbsences.ToString(), x.LeaveDays.ToString(), x.OvertimeHours.ToString("0.#", CultureInfo.InvariantCulture), x.MissionDays.ToString("0.#", CultureInfo.InvariantCulture), x.RemoteDays.ToString("0.#", CultureInfo.InvariantCulture) }; }).ToList());
            case "leave":
                var bals = (await repo.ToListAsync(repo.Query<LeaveBalance>().Where(b => b.Year == year))).Where(b => emps.Any(e => e.Id == b.EmployeeId)).Where(b=>me.EmployeeId==b.EmployeeId||me.Can(Perm.LeaveEvidence)).ToList();
                return new("leave", ["Code", "Name", "Leave type", "Entitled", "Carried over", "Used", "Remaining"],
                    bals.OrderBy(b => b.EmployeeId).Select(b => { var e = emps.First(x => x.Id == b.EmployeeId); return new List<string> { e.Code, e.FullName, me.EmployeeId==e.Id||me.Can(Perm.LeaveEvidence)?b.LeaveType?.Name??"":"Private leave", b.Entitled.ToString(), b.CarriedOver.ToString(), b.Used.ToString(), b.Remaining.ToString() }; }).ToList());
            case "payroll":
                if (!me.Can(Perm.ReportsFin)) throw new DomainException("err.forbidden");
                var run = await repo.FirstOrDefaultAsync(repo.Query<PayrollRun>().Where(r => r.Year == year && r.Month == month));
                var lines = run == null ? [] : await repo.ToListAsync(repo.Query<PayrollLine>().Where(l => l.RunId == run.Id));
                var byDept = lines.GroupBy(l => string.IsNullOrEmpty(l.EmployeeCodeSnapshot)?l.Employee!.Department?.Name ?? "":l.DepartmentSnapshot).OrderBy(g => g.Key);
                return new("payroll", ["Department", "Employees", "Gross", "Deductions", "Net"],
                    byDept.Select(g => new List<string> { g.Key, g.Count().ToString(), F(g.Sum(l => l.Gross)), F(g.Sum(l => l.TotalDeductions)), F(g.Sum(l => l.Net)) }).ToList());
            case "payrolltrend":
                if (!me.Can(Perm.ReportsFin)) throw new DomainException("err.forbidden");
                var months = Enumerable.Range(0, 6).Select(i => new DateTime(year, month, 1).AddMonths(i - 5)).ToList();
                var runs = await repo.ToListAsync(repo.Query<PayrollRun>());
                var trendRows = new List<List<string>>(); decimal? prevNet = null;
                foreach (var m in months)
                {
                    var r = runs.FirstOrDefault(x => x.Year == m.Year && x.Month == m.Month);
                    var ls = r == null ? [] : await repo.ToListAsync(repo.Query<PayrollLine>().Where(l => l.RunId == r.Id));
                    if (r == null || ls.Count == 0) { trendRows.Add([m.ToString("yyyy-MM"), "0", "-", "-", "-", "-"]); continue; }
                    var net = ls.Sum(l => l.Net);
                    trendRows.Add([m.ToString("yyyy-MM"), ls.Count.ToString(), F(ls.Sum(l => l.Gross)), F(ls.Sum(l => l.TotalDeductions)), F(net),
                        prevNet is > 0 ? ((net - prevNet.Value) / prevNet.Value * 100).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) : "-"]);
                    prevNet = net;
                }
                return new("payrolltrend", ["Month", "Employees", "Gross", "Deductions", "Net", "Net change % vs previous run"], trendRows);
            case "workflowsla":
            case "rejectionreasons":
                var vis2 = emps.Select(e => e.Id).ToHashSet();
                var all2 = new List<(string Kind, Approvable R)>();
                all2.AddRange((await repo.ToListAsync(repo.Query<LeaveRequest>())).Select(x => ("Leave", (Approvable)x)));
                all2.AddRange((await repo.ToListAsync(repo.Query<OvertimeRequest>())).Select(x => ("Overtime", (Approvable)x)));
                all2.AddRange((await repo.ToListAsync(repo.Query<AttendanceCorrection>())).Select(x => ("Attendance correction", (Approvable)x)));
                all2.AddRange((await repo.ToListAsync(repo.Query<AdvanceRequest>())).Select(x => ("Salary advance", (Approvable)x)));
                var scoped2 = all2.Where(x => vis2.Contains(x.R.EmployeeId)).ToList();
                if (key == "workflowsla")
                {
                    var sets = await repo.ToListAsync(repo.Query<AppSetting>().Where(x => x.Key.StartsWith("Workflow.EscalationHours.")));
                    var targets = new Dictionary<string, int>(); foreach (var (label, wf) in KindToWorkflow) { var h = PeopleHub.Application.Modules.Requests.ApprovalReminders.EffectiveEscalation(sets, wf); if (h > 0) targets[label] = h; }
                    return new("workflowsla", ["Request kind", "SLA target (hours)", "Decided in month", "Within target", "SLA %", "Pending beyond target"], SlaRows(scoped2, year, month, targets, DateTime.UtcNow));
                }
                var ids2 = scoped2.Select(x => x.R.Id).ToHashSet();
                var acts = (await repo.ToListAsync(repo.Query<ApprovalAction>().Where(a => a.Action.StartsWith("Rejected")))).Where(a => ids2.Contains(a.RequestId)).ToList();
                return new("rejectionreasons", ["Request kind", "Reason", "Count"], RejectionRows(scoped2, acts, year, month));
            case "approvalstats":
                var visible = emps.Select(e => e.Id).ToHashSet();
                var all = new List<(string Kind, Approvable R)>();
                all.AddRange((await repo.ToListAsync(repo.Query<LeaveRequest>())).Select(x => ("Leave", (Approvable)x)));
                all.AddRange((await repo.ToListAsync(repo.Query<OvertimeRequest>())).Select(x => ("Overtime", (Approvable)x)));
                all.AddRange((await repo.ToListAsync(repo.Query<AttendanceCorrection>())).Select(x => ("Attendance correction", (Approvable)x)));
                all.AddRange((await repo.ToListAsync(repo.Query<AdvanceRequest>())).Select(x => ("Salary advance", (Approvable)x)));
                return new("approvalstats", ["Request kind", "Submitted", "Approved", "Rejected", "Cancelled", "Pending now", "Avg hours to decision", "Oldest pending (days)"],
                    ApprovalRows(all.Where(x => visible.Contains(x.R.EmployeeId)), year, month, DateTime.UtcNow));
            case "documentexpiry":
                if (!me.Can(Perm.EmpManage)) throw new DomainException("err.forbidden");
                var docs = await repo.ToListAsync(repo.Query<EmployeeDocument>().Where(d => d.ExpiresOn != null));
                return new("documentexpiry", ["Code", "Name", "Document", "Expires on", "Days left"], DocumentExpiryRows(docs, emps, new DateTime(year, month, 1).AddMonths(1).AddDays(-1), 90));
            case "movements":
                var ms = new DateTime(year, month, 1); var me2 = ms.AddMonths(1);
                var ev = (await repo.ToListAsync(repo.Query<CareerEvent>())).Where(c => c.Date >= ms && c.Date < me2 && emps.Any(e => e.Id == c.EmployeeId)).OrderBy(c => c.Date).ThenBy(c => c.Id).ToList();
                return new("movements", ["Code", "Name", "Date", "Movement", "Details"], ev.Select(c => { var e = emps.First(x => x.Id == c.EmployeeId); return new List<string> { e.Code, e.FullName, c.Date.ToString("yyyy-MM-dd"), c.Type.ToString(), c.Details }; }).ToList());
            case "attendanceexceptions":
                if (!me.Can(Perm.AttManage) && !me.Can(Perm.AttTeam) && !me.Can(Perm.EmpManage)) throw new DomainException("err.forbidden");
                var as0 = new DateTime(year, month, 1); var ae0 = as0.AddMonths(1);
                var recs = (await repo.ToListAsync(repo.Query<AttendanceRecord>())).Where(r => r.Date >= as0 && r.Date < ae0 && emps.Any(e => e.Id == r.EmployeeId));
                return new("attendanceexceptions", ["Code", "Name", "Date", "Exception", "Minutes"], ExceptionRows(recs, emps, DateTime.UtcNow.Date));
            case "overtime":
                var os = new DateTime(year, month, 1); var oe = os.AddMonths(1);
                var ot = (await repo.ToListAsync(repo.Query<OvertimeRequest>())).Where(o => o.Date >= os && o.Date < oe && emps.Any(e => e.Id == o.EmployeeId)).OrderBy(o => o.Date).ToList();
                return new("overtime", ["Code", "Name", "Date", "Hours", "Multiplier", "Status"], ot.Select(o => { var e = emps.First(x => x.Id == o.EmployeeId); return new List<string> { e.Code, e.FullName, o.Date.ToString("yyyy-MM-dd"), o.Hours.ToString("0.##", CultureInfo.InvariantCulture), o.Multiplier.ToString("0.##", CultureInfo.InvariantCulture), o.Status.ToString() }; }).ToList());
            case "pipeline":
                if (!me.Can(Perm.TalentManage)) throw new DomainException("err.forbidden");
                var cands = await repo.ToListAsync(repo.Query<Candidate>());
                return new("pipeline", ["Opening", "Applied", "Screening", "Interview", "Offer", "Hired", "Rejected"], PipelineRows(cands));
            case "headcount":
                var allHist = await repo.ToListAsync(repo.Query<StatusHistory>());
                var rows = HeadcountRows(emps, allHist, year, month);
                return new("headcount", ["Department", "Headcount at start", "Hires", "Rehires", "Exits", "Headcount at end", "Turnover %"], rows);
            case "executive":
            {
                // US-PH3-010 part 2: read-only month-over-month executive summary, assembled from the same data as the headcount, attendance and payroll reports. Nothing is stored. No forecasting.
                var hist3 = await repo.ToListAsync(repo.Query<StatusHistory>());
                var pm2 = new DateTime(year, month, 1).AddMonths(-1);
                var cur = HeadcountRows(emps, hist3, year, month);
                var prev = HeadcountRows(emps, hist3, pm2.Year, pm2.Month);
                int Sum(List<List<string>> rr, int i) => rr.Sum(r => int.Parse(r[i], CultureInfo.InvariantCulture));
                string Turn(List<List<string>> rr) { var s = Sum(rr, 1); var e = Sum(rr, 5); var avg = (s + e) / 2m; return avg == 0 ? "-" : (Sum(rr, 4) / avg * 100m).ToString("0.0", CultureInfo.InvariantCulture); }
                var w2 = emps.Where(e => e.IsWorking).ToList();
                var sc = await attendance.SummariesAsync(w2, year, month);
                var sp = await attendance.SummariesAsync(w2, pm2.Year, pm2.Month);
                string Abs(Dictionary<int, AttendanceSummary> s) { var wd = s.Values.Sum(x => x.WorkingDays); return wd == 0 ? "-" : (100m * s.Values.Sum(x => x.AbsentDays) / wd).ToString("0.0", CultureInfo.InvariantCulture); }
                string Diff(string a, string b) => a == "-" || b == "-" ? "-" : (decimal.Parse(a, CultureInfo.InvariantCulture) - decimal.Parse(b, CultureInfo.InvariantCulture)).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture);
                var rows3 = new List<List<string>>();
                void Num(string label, int a, int b) => rows3.Add([label, a.ToString(), b.ToString(), (a - b).ToString("+0;-0;0", CultureInfo.InvariantCulture)]);
                Num("Headcount at month end", Sum(cur, 5), Sum(prev, 5));
                Num("Hires in month", Sum(cur, 2), Sum(prev, 2));
                Num("Exits in month", Sum(cur, 4), Sum(prev, 4));
                var tc = Turn(cur); var tp = Turn(prev);
                rows3.Add(["Turnover %", tc, tp, Diff(tc, tp)]);
                var ac = Abs(sc); var ap = Abs(sp);
                rows3.Add(["Absence rate %", ac, ap, Diff(ac, ap)]);
                if (me.Can(Perm.ReportsFin))
                {
                    var runs2 = await repo.ToListAsync(repo.Query<PayrollRun>());
                    async Task<decimal?> Gross(int yy, int mm) { var r0 = runs2.FirstOrDefault(x => x.Year == yy && x.Month == mm); if (r0 == null) return null; var ls = await repo.ToListAsync(repo.Query<PayrollLine>().Where(l => l.RunId == r0.Id)); return ls.Count == 0 ? null : ls.Sum(l => l.Gross); }
                    var gc = await Gross(year, month); var gp = await Gross(pm2.Year, pm2.Month);
                    rows3.Add(["Gross payroll (illustrative, not legally validated)", gc is { } g1 ? F(g1) : "-", gp is { } g2 ? F(g2) : "-", gc is > 0 && gp is > 0 ? ((gc.Value - gp.Value) / gp.Value * 100).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + "%" : "-"]);
                }
                return new("executive", ["Metric", "This month", "Previous month", "Change"], rows3);
            }
            default: // turnover
                var left = emps.Where(e => !e.IsWorking).ToList();
                var hist = await repo.ToListAsync(repo.Query<StatusHistory>());
                return new("turnover", ["Code", "Name", "Department", "Status", "Date", "Reason"],
                    left.Select(e => { var h = hist.Where(x => x.EmployeeId == e.Id).OrderByDescending(x => x.At).FirstOrDefault(); return new List<string> { e.Code, e.FullName, e.Department?.Name ?? "", e.Status.ToString(), h?.At.ToString("yyyy-MM-dd") ?? "", me.EmployeeId==e.Id||me.Can(Perm.EmpIdentity)?h?.Reason??"":"" }; }).ToList());
        }
    }

    /// <summary>Approval volume per request kind for one month. Submitted, approved, rejected and cancelled are counted by the month of creation or decision. Pending now is every request still open today. Average hours runs from creation to decision for requests decided in the month. No names or comments are included.</summary>
    /// <summary>Late, early leave, and missing check-in or check-out on past days. A day with no punch at all is not listed here (that is absence, shown in the attendance report).</summary>
    public static List<List<string>> ExceptionRows(IEnumerable<AttendanceRecord> recs, List<Employee> emps, DateTime today)
    {
        var rows = new List<(DateTime D, int Id, List<string> R)>();
        foreach (var r in recs)
        {
            var e = emps.FirstOrDefault(x => x.Id == r.EmployeeId); if (e == null) continue;
            void Add(string kind, int min) => rows.Add((r.Date, e.Id, new List<string> { e.Code, e.FullName, r.Date.ToString("yyyy-MM-dd"), kind, min.ToString() }));
            if (r.LateMinutes > 0) Add("Late", r.LateMinutes);
            if (r.EarlyLeaveMinutes > 0) Add("Early leave", r.EarlyLeaveMinutes);
            if (r.Date.Date < today && (r.CheckIn == null) != (r.CheckOut == null)) Add(r.CheckIn == null ? "Missing check-in" : "Missing check-out", 0);
        }
        return rows.OrderBy(x => x.D).ThenBy(x => x.Id).Select(x => x.R).ToList();
    }
    public static List<List<string>> PipelineRows(List<Candidate> cands) =>
        cands.GroupBy(c => c.JobOpeningId).OrderBy(g => g.Key).Select(g => { var title = g.First().Job?.Title ?? ("#" + g.Key); return new List<string> { title }.Concat(Enum.GetValues<CandidateStage>().Select(st => g.Count(c => c.Stage == st).ToString())).ToList(); }).ToList();
    /// <summary>Report labels mapped to workflow kinds, to find each kind's escalation hours (the only SLA target the system has; none is invented).</summary>
    public static readonly (string Label, string Workflow)[] KindToWorkflow = [("Leave", "Leave"), ("Overtime", "Overtime"), ("Attendance correction", "Correction"), ("Salary advance", "Advance")];
    /// <summary>US-PH3-009 SLA performance per request kind: requests decided (approved or rejected) in the month, how many were decided within the kind's target hours, and open requests already past the target. No target set means no percentage.</summary>
    public static List<List<string>> SlaRows(IEnumerable<(string Kind, Approvable R)> items, int year, int month, IDictionary<string, int> targets, DateTime now)
    {
        var start = new DateTime(year, month, 1); var end = start.AddMonths(1); var rows = new List<List<string>>();
        foreach (var g in items.GroupBy(x => x.Kind).OrderBy(g => g.Key))
        {
            var rs = g.Select(x => x.R).ToList(); var dec = rs.Where(r => r.Status is RequestStatus.Approved or RequestStatus.Rejected).Where(r => r.DecidedAt >= start && r.DecidedAt < end).ToList();
            if (!targets.TryGetValue(g.Key, out var t)) { rows.Add([g.Key, "not set", dec.Count.ToString(), "-", "-", "-"]); continue; }
            var within = dec.Count(r => (r.DecidedAt!.Value - r.CreatedAt).TotalHours <= t);
            var over = rs.Count(r => r.Status == RequestStatus.Pending && (now - r.CreatedAt).TotalHours > t);
            rows.Add([g.Key, t.ToString(), dec.Count.ToString(), within.ToString(), dec.Count == 0 ? "-" : (100m * within / dec.Count).ToString("0.#", CultureInfo.InvariantCulture), over.ToString()]);
        }
        return rows;
    }
    static readonly Dictionary<string, string> LabelToWorkflow = KindToWorkflow.ToDictionary(x => x.Label, x => x.Workflow);
    /// <summary>US-PH3-009 rejection reasons: for requests rejected in the month, the reason text given at rejection, grouped per kind (case-insensitive, first 80 characters). Blank reasons are counted as "(no reason given)".</summary>
    public static List<List<string>> RejectionRows(IEnumerable<(string Kind, Approvable R)> items, IEnumerable<ApprovalAction> actions, int year, int month)
    {
        var start = new DateTime(year, month, 1); var end = start.AddMonths(1); var acts = actions.ToList(); var tally = new Dictionary<(string, string), int>();
        foreach (var (kind, r) in items.Where(x => x.R.Status == RequestStatus.Rejected && x.R.DecidedAt >= start && x.R.DecidedAt < end))
        {
            var wf = LabelToWorkflow.GetValueOrDefault(kind, kind);
            var a = acts.Where(x => x.RequestId == r.Id && (x.Kind == wf || x.Kind == kind)).OrderByDescending(x => x.At).FirstOrDefault();
            var reason = (a?.Comment ?? "").Trim(); if (reason.Length > 80) reason = reason[..80]; if (reason.Length == 0) reason = "(no reason given)";
            var k = (kind, reason.ToLowerInvariant()); tally[k] = tally.GetValueOrDefault(k) + 1;
        }
        return tally.OrderBy(x => x.Key.Item1).ThenByDescending(x => x.Value).ThenBy(x => x.Key.Item2).Select(x => new List<string> { x.Key.Item1, x.Key.Item2, x.Value.ToString() }).ToList();
    }
    public static List<List<string>> ApprovalRows(IEnumerable<(string Kind, Approvable R)> items, int year, int month, DateTime now)
    {
        var start = new DateTime(year, month, 1); var end = start.AddMonths(1);
        var rows = new List<List<string>>();
        foreach (var g in items.GroupBy(x => x.Kind).OrderBy(g => g.Key))
        {
            var rs = g.Select(x => x.R).ToList();
            var decided = rs.Where(r => r.Status != RequestStatus.Pending && r.DecidedAt >= start && r.DecidedAt < end).ToList();
            var timed = decided.Where(r => r.Status is RequestStatus.Approved or RequestStatus.Rejected).ToList();
            var pending = rs.Where(r => r.Status == RequestStatus.Pending).ToList();
            rows.Add([g.Key, rs.Count(r => r.CreatedAt >= start && r.CreatedAt < end).ToString(),
                decided.Count(r => r.Status == RequestStatus.Approved).ToString(), decided.Count(r => r.Status == RequestStatus.Rejected).ToString(), decided.Count(r => r.Status == RequestStatus.Cancelled).ToString(),
                pending.Count.ToString(), timed.Count == 0 ? "-" : timed.Average(r => (r.DecidedAt!.Value - r.CreatedAt).TotalHours).ToString("0.0", CultureInfo.InvariantCulture),
                pending.Count == 0 ? "-" : Math.Floor(pending.Max(r => (now - r.CreatedAt).TotalDays)).ToString("0", CultureInfo.InvariantCulture)]);
        }
        return rows;
    }

    /// <summary>US-PH2-019 documents already expired or expiring within the window after the end of the chosen month, for working employees only. Days left is negative when already expired. Oldest expiry first.</summary>
    public static List<List<string>> DocumentExpiryRows(IEnumerable<EmployeeDocument> docs, List<Employee> emps, DateTime asOf, int windowDays)
    {
        var byId = emps.Where(e => e.IsWorking).ToDictionary(e => e.Id);
        return docs.Where(d => d.ExpiresOn != null && byId.ContainsKey(d.EmployeeId) && d.ExpiresOn.Value.Date <= asOf.Date.AddDays(windowDays))
            .OrderBy(d => d.ExpiresOn).ThenBy(d => d.Id)
            .Select(d => new List<string> { byId[d.EmployeeId].Code, byId[d.EmployeeId].FullName, d.Title, d.ExpiresOn!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ((int)(d.ExpiresOn.Value.Date - asOf.Date).TotalDays).ToString(CultureInfo.InvariantCulture) }).ToList();
    }

    static bool Gone(EmployeeStatus s) => s is EmployeeStatus.Resigned or EmployeeStatus.Terminated or EmployeeStatus.Retired;

    /// <summary>Headcount means employed on the day: hired on or before it and not in a final status (Resigned, Terminated, Retired) after replaying
    /// the status history up to that day. Suspended and on-leave employees still count. Turnover % is exits in the month divided by the average
    /// of start and end headcount, shown as "-" when that average is zero. Rehires are counted separately from hires.</summary>
    public static List<List<string>> HeadcountRows(List<Employee> emps, List<StatusHistory> history, int year, int month)
    {
        var monthStart = new DateTime(year, month, 1);
        var nextMonth = monthStart.AddMonths(1);
        bool Employed(Employee e, DateTime before)
        {
            if (e.HireDate >= before) return false;
            var last = history.Where(h => h.EmployeeId == e.Id && h.At < before).OrderBy(h => h.At).ThenBy(h => h.Id).LastOrDefault();
            return last == null || !Gone(last.To);
        }
        return emps.GroupBy(e => e.Department?.Name ?? "").OrderBy(g => g.Key).Select(g =>
        {
            var start = g.Count(e => Employed(e, monthStart));
            var end = g.Count(e => Employed(e, nextMonth));
            var hires = g.Count(e => e.HireDate >= monthStart && e.HireDate < nextMonth);
            var ids = g.Select(e => e.Id).ToHashSet();
            var inMonth = history.Where(h => ids.Contains(h.EmployeeId) && h.At >= monthStart && h.At < nextMonth).ToList();
            var exits = inMonth.Count(h => !Gone(h.From) && Gone(h.To));
            var rehires = inMonth.Count(h => Gone(h.From) && !Gone(h.To));
            var avg = (start + end) / 2m;
            var rate = avg == 0 ? "-" : (exits / avg * 100m).ToString("0.0", CultureInfo.InvariantCulture);
            return new List<string> { g.Key, start.ToString(), hires.ToString(), rehires.ToString(), exits.ToString(), end.ToString(), rate };
        }).ToList();
    }

    // Quoting alone does not stop spreadsheet formula interpretation. Keep this
    // separate from the bank interchange serializer, whose values must stay exact.
    public static string SpreadsheetCell(string? value)
    {
        value??="";var trimmed=value.TrimStart();
        if((trimmed.Length>0&&"=+-@".Contains(trimmed[0]))||value.Any(c=>c is '\t' or '\r' or '\n'))value="'"+value;
        return "\"" + (value ?? "").Replace("\"", "\"\"") + "\"";
    }
    public static string ToCsv(ReportTable t)
    {
        var sb = new StringBuilder("\uFEFF").AppendLine(string.Join(',', t.Columns.Select(SpreadsheetCell)));
        foreach (var r in t.Rows) sb.AppendLine(string.Join(',', r.Select(SpreadsheetCell)));
        return sb.ToString();
    }
}
