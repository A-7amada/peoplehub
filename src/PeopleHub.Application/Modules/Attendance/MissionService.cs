using System.Globalization;
using PeopleHub.Domain.Entities;
using PeopleHub.Domain.Interfaces;

using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Organization;
using PeopleHub.Application.Modules.Requests;
namespace PeopleHub.Application.Modules.Attendance;

public record MissionRow(MissionRequest Mission, Employee Employee, string? Department, string? DepartmentAr);

/// <summary>MIS-001..006: employee missions. Approval runs through the shared approval inbox (kind "Mission", default cycle manager then HR, editable in the workflow admin).</summary>
public class MissionService(IRepository repo, AccessScope scope, ICurrentUser me, AuditService audit, NotificationService notify, AppClock clock, WorkflowService flows)
{
    public const string Kind = "Mission";
    static readonly string[] Keys = ["Mission.AllowancePerDay", "Mission.AllowRetroactiveByHr", "Mission.AllowHalfDay", "Mission.CountsAsOvertime"];

    public static MissionRules ParseRules(IEnumerable<AppSetting> rows)
    {
        var list = rows.ToList();
        string? V(string k) => list.FirstOrDefault(x => x.Key == k)?.Value;
        bool B(string k, bool d) => bool.TryParse(V(k), out var b) ? b : d;
        var allowance = decimal.TryParse(V(Keys[0]), NumberStyles.Number, CultureInfo.InvariantCulture, out var a) && a >= 0 && a <= 1000000 ? a : 0m;
        return new MissionRules(allowance, B(Keys[1], true), B(Keys[2], true), B(Keys[3], false));
    }

    public async Task<MissionRules> RulesAsync() => ParseRules(await repo.ToListAsync(repo.Query<AppSetting>().Where(x => x.Key.StartsWith("Mission."))));

    public Task SetRulesAsync(decimal allowancePerDay, bool allowRetroactive, bool allowHalfDay, bool countsAsOvertime) => repo.AtomicAsync(async () =>
    {
        if (!me.Can(Perm.AttManage)) throw new DomainException("err.forbidden");
        if (allowancePerDay < 0 || allowancePerDay > 1000000 || decimal.Round(allowancePerDay, 2) != allowancePerDay) throw new DomainException("err.required");
        var values = new[] { allowancePerDay.ToString(CultureInfo.InvariantCulture), allowRetroactive.ToString(), allowHalfDay.ToString(), countsAsOvertime.ToString() };
        for (var i = 0; i < Keys.Length; i++)
        {
            var key = Keys[i];
            var row = await repo.FirstOrDefaultAsync(repo.Query<AppSetting>().Where(x => x.Key == key));
            if (row == null) { row = new() { Key = key }; repo.Add(row); }
            row.Value = values[i];
        }
        audit.Log("MissionRules", "Company", "Mission", $"allowance/day {allowancePerDay}, HR retroactive {allowRetroactive}, half-day {allowHalfDay}, counts as overtime {countsAsOvertime}; applies to new payroll calculations and new requests");
        await repo.SaveAsync();
    });

    /// <summary>The default cycle (manager, then HR) is created on first use for companies that existed before missions.</summary>
    public Task EnsureWorkflowAsync() => repo.AtomicAsync(EnsureWorkflowCoreAsync);
    private async Task EnsureWorkflowCoreAsync()
    {
        if (await repo.AnyAsync(repo.Query<WorkflowDefinition>().Where(w => w.Kind == Kind))) return;
        var w = new WorkflowDefinition { Kind = Kind, Description = "Manager, then HR" };
        repo.Add(w);
        await repo.SaveAsync();
        repo.Add(new WorkflowStep { WorkflowId = w.Id, Order = 1, Approver = ApproverType.DirectManager });
        repo.Add(new WorkflowStep { WorkflowId = w.Id, Order = 2, Approver = ApproverType.Role, RoleCode = ApprovalStage.HR });
        await repo.SaveAsync();
    }

    async Task<IEnumerable<DateTime>> HolidaysAsync(Employee e, DateTime start, DateTime end)
    {
        var assignments = await repo.ToListAsync(repo.Query<EmployeeAssignment>().Where(x => x.EmployeeId == e.Id));
        var hs = await repo.ToListAsync(repo.Query<Holiday>().Where(h => h.Date >= start && h.Date <= end));
        return hs.Where(h => HolidayCalendar.Applies(h, e, h.Date, assignments)).Select(h => h.Date).ToList();
    }

    async Task CheckNoConflictAsync(MissionRequest req)
    {
        var mine = await repo.ToListAsync(repo.Query<MissionRequest>().Where(m => m.EmployeeId == req.EmployeeId));
        if (mine.Any(req.Overlaps)) throw new DomainException("err.missionOverlap");
        var leaves = await repo.ToListAsync(repo.Query<LeaveRequest>().Where(l => l.EmployeeId == req.EmployeeId));
        if (leaves.Any(req.OverlapsLeave)) throw new DomainException("err.overlap");
    }

    public Task RequestAsync(DateTime start, DateTime end, string? destination, string? purpose, string? partOfDay, string? attToken = null, string? attName = null)
        => repo.AtomicAsync(() => RequestCoreAsync(start, end, destination, purpose, partOfDay, attToken, attName));
    private async Task RequestCoreAsync(DateTime start, DateTime end, string? destination, string? purpose, string? partOfDay, string? attToken, string? attName)
    {
        var e = await repo.FirstOrDefaultAsync(repo.Query<Employee>().Where(x => x.Id == (me.EmployeeId ?? -1))) ?? throw new DomainException("err.forbidden");
        await EnsureWorkflowAsync();
        var rules = await RulesAsync();
        var req = MissionRequest.Create(e, start, end, destination, purpose, partOfDay, clock.Today, await HolidaysAsync(e, start.Date, end.Date), rules);
        await flows.RouteRequestAsync(Kind, req, e, req.Days);
        await CheckNoConflictAsync(req);
        e.LeaveRequestStamp = Guid.NewGuid().ToString("N"); // concurrent requests for one employee contend on the employee revision
        req.Employee = e; req.AttachmentToken = attToken; req.AttachmentName = attToken == null ? null : attName;
        repo.Add(req);
        await notify.NotifyStageAsync(req, $"{e.FullName}: mission {req.Destination} {req.StartDate:yyyy-MM-dd} → {req.EndDate:yyyy-MM-dd} ({req.Days})");
        await repo.SaveAsync();
        flows.RecordAutoApprovals(Kind, req);
        await repo.SaveAsync();
    }

    async Task RequireOpenPeriodAsync(int employeeId, DateTime start, DateTime end)
    {
        for (var m = new DateTime(start.Year, start.Month, 1); m <= end.Date; m = m.AddMonths(1))
        {
            if (await repo.AnyAsync(repo.Query<AttendancePeriodLock>().Where(x => x.EmployeeId == employeeId && x.Year == m.Year && x.Month == m.Month))) throw new DomainException("err.attendanceLocked");
            var y = m.Year; var mo = m.Month;
            if (await repo.AnyAsync(repo.Query<PayrollRun>().Where(r => r.Year == y && r.Month == mo && (r.Status == PayrollStatus.Finalized || r.Status == PayrollStatus.Paid)))) throw new DomainException("err.payrollLocked");
        }
    }

    /// <summary>MIS-005: HR enters a mission after the fact. Approved at once, with a reason, an approval-trail row and an audit entry.</summary>
    public Task HrEnterAsync(int employeeId, DateTime start, DateTime end, string? destination, string? purpose, string? partOfDay, string? reason)
        => repo.AtomicAsync(() => HrEnterCoreAsync(employeeId, start, end, destination, purpose, partOfDay, reason));
    private async Task HrEnterCoreAsync(int employeeId, DateTime start, DateTime end, string? destination, string? purpose, string? partOfDay, string? reason)
    {
        if (!me.Can(Perm.AttManage)) throw new DomainException("err.forbidden");
        if (employeeId == me.EmployeeId) throw new DomainException("err.missionSelf"); // nobody approves their own request
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainException("err.reasonRequired");
        var rules = await RulesAsync();
        if (!rules.AllowRetroactiveByHr && start.Date < clock.Today) throw new DomainException("err.missionRetroOff");
        var e = await repo.FirstOrDefaultAsync(repo.Query<Employee>().Where(x => x.Id == employeeId)) ?? throw new DomainException("err.notFound");
        await EnsureWorkflowAsync();
        var req = MissionRequest.Create(e, start, end, destination, purpose, partOfDay, clock.Today, await HolidaysAsync(e, start.Date, end.Date), rules, retroactive: start.Date < clock.Today, enteredBy: me.Email);
        await RequireOpenPeriodAsync(employeeId, req.StartDate, req.EndDate);
        await CheckNoConflictAsync(req);
        req.Route = ApprovalStage.HR; req.StageIndex = 1; req.Status = RequestStatus.Approved; req.DecidedAt = clock.UtcNow; req.Comment = reason.Trim();
        e.LeaveRequestStamp = Guid.NewGuid().ToString("N");
        req.Employee = e;
        repo.Add(req);
        await repo.SaveAsync();
        repo.Add(new ApprovalAction { Kind = Kind, RequestId = req.Id, Actor = me.Email, Action = "HrEntered", Comment = reason.Trim(), At = clock.UtcNow });
        audit.Log("Create", "Mission", req.Id, $"{e.Code} {req.StartDate:yyyy-MM-dd}→{req.EndDate:yyyy-MM-dd} entered by HR{(req.Retroactive ? " retroactively" : "")}; {reason.Trim()}");
        await notify.NotifyEmployeeAsync(employeeId, "notif.approved", $"Mission #{req.Id}", "/Missions");
        await repo.SaveAsync();
    }

    /// <summary>MIS-002: HR (or the owner with attendance rights) cancels an approved mission. The days become absent again unless otherwise covered.</summary>
    public Task CancelApprovedAsync(int id, string? reason) => repo.AtomicAsync(async () =>
    {
        if (!me.Can(Perm.AttManage)) throw new DomainException("err.forbidden");
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainException("err.reasonRequired");
        var m = await repo.FirstOrDefaultAsync(repo.Query<MissionRequest>().Where(x => x.Id == id)) ?? throw new DomainException("err.notFound");
        await RequireOpenPeriodAsync(m.EmployeeId, m.StartDate, m.EndDate);
        m.CancelApproved(reason, clock.UtcNow);
        repo.Add(new ApprovalAction { Kind = Kind, RequestId = m.Id, Actor = me.Email, Action = "Cancelled", Comment = reason!.Trim(), At = clock.UtcNow });
        audit.Log("Cancel", "Mission", m.Id, $"approved mission cancelled; {reason.Trim()}");
        await notify.NotifyEmployeeAsync(m.EmployeeId, "notif.cancelled", $"Mission #{m.Id}: {reason}", "/Missions");
        await repo.SaveAsync();
    });

    public async Task<List<MissionRow>> ListAsync(int? employeeId = null, int? departmentId = null, DateTime? from = null, DateTime? to = null, RequestStatus? status = null)
    {
        var ids = await scope.VisibleEmployeeIdsAsync();
        var items = await repo.ToListAsync(repo.Query<MissionRequest>().Where(m => (ids == null || ids.Contains(m.EmployeeId) || m.EmployeeId == me.EmployeeId)
            && (employeeId == null || m.EmployeeId == employeeId) && (status == null || m.Status == status)
            && (from == null || m.EndDate >= from) && (to == null || m.StartDate <= to)).OrderByDescending(m => m.StartDate).ThenByDescending(m => m.Id));
        return items.Where(m => m.Employee != null && (departmentId == null || m.Employee.DepartmentId == departmentId)).Select(m => new MissionRow(m,
            new Employee { Id = m.Employee!.Id, Code = m.Employee.Code, FullName = m.Employee.FullName, FullNameAr = m.Employee.FullNameAr },
            m.Employee.Department?.Name, m.Employee.Department?.NameAr)).ToList();
    }

    /// <summary>Rows for the CSV/Excel export: only what the caller's filter and data scope allow.</summary>
    public static List<List<string>> ExportRows(IEnumerable<MissionRow> rows, bool ar) =>
        [[ar ? "الكود" : "Code", ar ? "الموظف" : "Employee", ar ? "الإدارة" : "Department", ar ? "من" : "From", ar ? "إلى" : "To", ar ? "الأيام" : "Days", ar ? "الوجهة" : "Destination", ar ? "الغرض" : "Purpose", ar ? "الحالة" : "Status", ar ? "بأثر رجعي" : "Retroactive"],
         .. rows.Select(r => new List<string> { r.Employee.Code, ar && !string.IsNullOrEmpty(r.Employee.FullNameAr) ? r.Employee.FullNameAr : r.Employee.FullName, (ar ? r.DepartmentAr : r.Department) ?? "",
             r.Mission.StartDate.ToString("yyyy-MM-dd"), r.Mission.EndDate.ToString("yyyy-MM-dd"), r.Mission.Days.ToString("0.#", CultureInfo.InvariantCulture), r.Mission.Destination, r.Mission.Purpose, r.Mission.Status.ToString(), r.Mission.Retroactive ? "yes" : "no" })];
}
