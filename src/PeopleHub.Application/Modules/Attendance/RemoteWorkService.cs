using System.Globalization;
using PeopleHub.Domain.Entities;
using PeopleHub.Domain.Interfaces;

using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Organization;
using PeopleHub.Application.Modules.Requests;
namespace PeopleHub.Application.Modules.Attendance;

public record RemoteRow(RemoteWorkRequest Request, Employee Employee, string? Department, string? DepartmentAr);

/// <summary>US-RW-001..004: remote work (العمل عن بعد). Policy per company, requests (days or weekly pattern), manager-then-HR approval
/// through the shared approval inbox (kind "Remote"). Remote days are payroll-neutral: never a deduction, never an allowance.</summary>
public class RemoteWorkService(IRepository repo, AccessScope scope, ICurrentUser me, AuditService audit, NotificationService notify, AppClock clock, WorkflowService flows)
{
    public const string Kind = "Remote";
    public static readonly string[] Keys = ["Remote.Enabled", "Remote.MaxDaysPerMonth", "Remote.EmploymentTypes", "Remote.ApprovalNeeded", "Remote.NoticeDays", "Remote.AllowSameDay", "Remote.RequireCheckInOut", "Remote.OvertimeOnRemote",
        "Remote.ProofMode", "Remote.AllowedIps", "Remote.GpsLat", "Remote.GpsLon", "Remote.GpsRadiusM", "Remote.KeepRawLocation", "Remote.LocationRetentionDays"];

    public static RemoteWorkRules ParseRules(IEnumerable<AppSetting> rows)
    {
        var list = rows.ToList();
        string? V(string k) => list.FirstOrDefault(x => x.Key == k)?.Value;
        bool B(string k, bool d) => bool.TryParse(V(k), out var b) ? b : d;
        int I(string k, int d) => int.TryParse(V(k), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : d;
        var types = V(Keys[2]);
        double? D(string k) => double.TryParse(V(k), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
        return new RemoteWorkRules(B(Keys[0], false), Math.Clamp(I(Keys[1], 4), 0, 31),
            string.IsNullOrWhiteSpace(types) ? "FullTime,PartTime,Contractor" : types.Trim(),
            B(Keys[3], true), Math.Clamp(I(Keys[4], 1), 0, 30), B(Keys[5], false), B(Keys[6], true), B(Keys[7], true),
            Enum.TryParse<RemoteProofMode>(V(Keys[8]), out var pm) ? pm : RemoteProofMode.None, (V(Keys[9]) ?? "").Trim(),
            D(Keys[10]), D(Keys[11]), Math.Clamp(I(Keys[12], 500), 10, 50000), B(Keys[13], false), Math.Clamp(I(Keys[14], 30), 1, 365));
    }

    public async Task<RemoteWorkRules> RulesAsync() => ParseRules(await repo.ToListAsync(repo.Query<AppSetting>().Where(x => x.Key.StartsWith("Remote."))));

    public Task SetRulesAsync(bool enabled, int maxDaysPerMonth, string? employmentTypes, bool approvalNeeded, int noticeDays, bool allowSameDay, bool requireCheckInOut, bool overtimeOnRemote,
        RemoteProofMode proofMode = RemoteProofMode.None, string? allowedIps = null, double? gpsLat = null, double? gpsLon = null, int gpsRadiusM = 500, bool keepRawLocation = false, int locationRetentionDays = 30) => repo.AtomicAsync(async () =>
    {
        if (!me.Can(Perm.AttManage)) throw new DomainException("err.forbidden");
        if (maxDaysPerMonth < 0 || maxDaysPerMonth > 31 || noticeDays < 0 || noticeDays > 30) throw new DomainException("err.required");
        var types = string.IsNullOrWhiteSpace(employmentTypes) ? "" : string.Join(',', employmentTypes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        if (types.Split(',', StringSplitOptions.RemoveEmptyEntries).Any(t => !Enum.TryParse<EmploymentType>(t, out _))) throw new DomainException("err.remoteType");
        if (enabled && types.Length == 0) throw new DomainException("err.remoteType");
        // US-RW-008a/b validation: every allowlist entry must parse; GPS mode needs a company point and a sane radius/retention.
        var ips = (allowedIps ?? "").Trim();
        foreach (var entry in ips.Split(new[] { ',', ' ', '\n', '\r', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = entry.Split('/');
            if (!System.Net.IPAddress.TryParse(parts[0], out var net) || parts.Length > 2) throw new DomainException("err.remoteIps");
            var bits = net.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 32 : 128;
            if (parts.Length == 2 && (!int.TryParse(parts[1], out var px) || px < 0 || px > bits)) throw new DomainException("err.remoteIps");
        }
        if (gpsRadiusM < 10 || gpsRadiusM > 50000 || locationRetentionDays < 1 || locationRetentionDays > 365) throw new DomainException("err.required");
        if (gpsLat is < -90 or > 90 || gpsLon is < -180 or > 180) throw new DomainException("err.required");
        if (proofMode == RemoteProofMode.Gps && (gpsLat == null || gpsLon == null)) throw new DomainException("err.required");
        var values = new[] { enabled.ToString(), maxDaysPerMonth.ToString(CultureInfo.InvariantCulture), types, approvalNeeded.ToString(), noticeDays.ToString(CultureInfo.InvariantCulture), allowSameDay.ToString(), requireCheckInOut.ToString(), overtimeOnRemote.ToString(),
            proofMode.ToString(), ips, gpsLat?.ToString(CultureInfo.InvariantCulture) ?? "", gpsLon?.ToString(CultureInfo.InvariantCulture) ?? "", gpsRadiusM.ToString(CultureInfo.InvariantCulture), keepRawLocation.ToString(), locationRetentionDays.ToString(CultureInfo.InvariantCulture) };
        for (var i = 0; i < Keys.Length; i++)
        {
            var key = Keys[i];
            var row = await repo.FirstOrDefaultAsync(repo.Query<AppSetting>().Where(x => x.Key == key));
            if (row == null) { row = new() { Key = key }; repo.Add(row); }
            row.Value = values[i];
        }
        audit.Log("RemoteRules", "Company", "Remote", $"remote work {(enabled ? "enabled" : "disabled")}; max {maxDaysPerMonth} days/month; types {types}; approval {approvalNeeded}; notice {noticeDays}d; same-day {allowSameDay}; check-in/out required {requireCheckInOut}; overtime on remote days {overtimeOnRemote}; proof {proofMode}; raw location kept {keepRawLocation} (retention {locationRetentionDays}d); approved requests unchanged");
        await repo.SaveAsync();
    });

    /// <summary>US-RW-008b: the employee's own GPS consent (opt-in). Audited.</summary>
    public Task ConsentGpsAsync() => repo.AtomicAsync(async () =>
    {
        var empId = me.EmployeeId ?? throw new DomainException("err.forbidden");
        if ((await RulesAsync()).ProofMode != RemoteProofMode.Gps) throw new DomainException("err.remoteOff");
        var existing = await repo.FirstOrDefaultAsync(repo.Query<RemoteGpsConsent>().Where(x => x.EmployeeId == empId && x.RevokedAt == null));
        if (existing != null) return;
        repo.Add(new RemoteGpsConsent { EmployeeId = empId, ConsentedAt = clock.UtcNow });
        audit.Log("Consent", "RemoteGps", empId, "GPS consent given");
        await repo.SaveAsync();
    });

    /// <summary>US-RW-008b: revoking stops collection from the next punch. Audited.</summary>
    public Task RevokeGpsAsync() => repo.AtomicAsync(async () =>
    {
        var empId = me.EmployeeId ?? throw new DomainException("err.forbidden");
        var existing = await repo.FirstOrDefaultAsync(repo.Query<RemoteGpsConsent>().Where(x => x.EmployeeId == empId && x.RevokedAt == null)) ?? throw new DomainException("err.notFound");
        existing.RevokedAt = clock.UtcNow;
        audit.Log("Revoke", "RemoteGps", empId, "GPS consent revoked");
        await repo.SaveAsync();
    });

    public async Task<RemoteGpsConsent?> GpsConsentAsync()
    {
        var empId = me.EmployeeId ?? -1;
        return await repo.FirstOrDefaultAsync(repo.Query<RemoteGpsConsent>().Where(x => x.EmployeeId == empId && x.RevokedAt == null));
    }

    /// <summary>US-RW-002: HR grants a per-employee eligibility override (fully remote role etc.) with a mandatory reason. Audited.</summary>
    public Task GrantEligibilityAsync(int employeeId, int maxDaysPerMonth, string? reason) => repo.AtomicAsync(async () =>
    {
        if (!me.Can(Perm.AttManage)) throw new DomainException("err.forbidden");
        if (maxDaysPerMonth < 1 || maxDaysPerMonth > 31 || string.IsNullOrWhiteSpace(reason)) throw new DomainException("err.reasonRequired");
        var e = await repo.FirstOrDefaultAsync(repo.Query<Employee>().Where(x => x.Id == employeeId)) ?? throw new DomainException("err.notFound");
        var existing = await repo.ToListAsync(repo.Query<RemoteWorkEligibility>().Where(x => x.EmployeeId == employeeId && x.RevokedAt == null));
        foreach (var x in existing) { x.RevokedAt = clock.UtcNow; x.RevokedBy = me.Email; x.RevokeReason = "replaced"; }
        var row = new RemoteWorkEligibility { EmployeeId = employeeId, MaxDaysPerMonth = maxDaysPerMonth, Reason = reason.Trim(), GrantedBy = me.Email, GrantedAt = clock.UtcNow };
        repo.Add(row);
        audit.Log("Create", "RemoteEligibility", employeeId, $"{e.Code}: up to {maxDaysPerMonth} remote days/month; {reason.Trim()}");
        await repo.SaveAsync();
    });

    public Task RevokeEligibilityAsync(int id, string? reason) => repo.AtomicAsync(async () =>
    {
        if (!me.Can(Perm.AttManage)) throw new DomainException("err.forbidden");
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainException("err.reasonRequired");
        var row = await repo.FirstOrDefaultAsync(repo.Query<RemoteWorkEligibility>().Where(x => x.Id == id && x.RevokedAt == null)) ?? throw new DomainException("err.notFound");
        row.RevokedAt = clock.UtcNow; row.RevokedBy = me.Email; row.RevokeReason = reason.Trim();
        audit.Log("Delete", "RemoteEligibility", row.EmployeeId, $"override revoked; {reason.Trim()}");
        await repo.SaveAsync();
    });

    public async Task<List<RemoteWorkEligibility>> EligibilityAsync() => await repo.ToListAsync(repo.Query<RemoteWorkEligibility>().Where(x => x.RevokedAt == null).OrderBy(x => x.Id));

    /// <summary>The default cycle (manager, then HR) is created on first use for companies that existed before remote work.</summary>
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

    async Task<int> CapForAsync(int employeeId, RemoteWorkRules rules)
    {
        var over = await repo.FirstOrDefaultAsync(repo.Query<RemoteWorkEligibility>().Where(x => x.EmployeeId == employeeId && x.RevokedAt == null));
        return over?.MaxDaysPerMonth ?? rules.MaxDaysPerMonth;
    }

    /// <summary>Monthly cap at request and at approval (US-RW-003): pending and approved non-cancelled days count.</summary>
    public async Task CheckCapAsync(RemoteWorkRequest req, RemoteWorkRules rules)
    {
        var cap = await CapForAsync(req.EmployeeId, rules);
        var mine = await repo.ToListAsync(repo.Query<RemoteWorkDay>().Where(d => d.Request!.EmployeeId == req.EmployeeId && d.RequestId != req.Id
            && !d.Cancelled && (d.Request.Status == RequestStatus.Pending || d.Request.Status == RequestStatus.Approved)));
        foreach (var g in req.ExpandedDays.Where(d => !d.Cancelled).GroupBy(d => (d.Date.Year, d.Date.Month)))
            if (mine.Count(d => d.Date.Year == g.Key.Year && d.Date.Month == g.Key.Month) + g.Count() > cap) throw new DomainException("err.remoteCap");
    }

    async Task CheckNoConflictAsync(RemoteWorkRequest req)
    {
        var dates = req.ExpandedDays.Where(d => !d.Cancelled).Select(d => d.Date.Date).ToHashSet();
        if (dates.Count == 0) return;
        var mine = await repo.ToListAsync(repo.Query<RemoteWorkDay>().Where(d => d.Request!.EmployeeId == req.EmployeeId && d.RequestId != req.Id
            && !d.Cancelled && (d.Request.Status == RequestStatus.Pending || d.Request.Status == RequestStatus.Approved)));
        if (mine.Any(d => dates.Contains(d.Date.Date))) throw new DomainException("err.remoteOverlap");
        var missions = await repo.ToListAsync(repo.Query<MissionRequest>().Where(m => m.EmployeeId == req.EmployeeId && (m.Status == RequestStatus.Pending || m.Status == RequestStatus.Approved)));
        if (missions.Any(m => dates.Any(d => m.StartDate.Date <= d && d <= m.EndDate.Date))) throw new DomainException("err.missionOverlap");
        var leaves = await repo.ToListAsync(repo.Query<LeaveRequest>().Where(l => l.EmployeeId == req.EmployeeId && (l.Status == RequestStatus.Pending || l.Status == RequestStatus.Approved)));
        if (leaves.Any(l => dates.Any(d => l.StartDate.Date <= d && d <= l.EndDate.Date))) throw new DomainException("err.overlap");
    }

    public Task RequestAsync(DateTime start, DateTime end, string? weekDays, string? reason)
        => repo.AtomicAsync(() => RequestCoreAsync(start, end, weekDays, reason));
    private async Task RequestCoreAsync(DateTime start, DateTime end, string? weekDays, string? reason)
    {
        var e = await repo.FirstOrDefaultAsync(repo.Query<Employee>().Where(x => x.Id == (me.EmployeeId ?? -1))) ?? throw new DomainException("err.forbidden");
        await EnsureWorkflowAsync();
        var rules = await RulesAsync();
        var req = RemoteWorkRequest.Create(e, start, end, weekDays, reason, clock.Today, await HolidaysAsync(e, start.Date, end.Date), rules);
        await flows.RouteRequestAsync(Kind, req, e, req.Days);
        await CheckCapAsync(req, rules);
        await CheckNoConflictAsync(req);
        e.LeaveRequestStamp = Guid.NewGuid().ToString("N"); // concurrent requests for one employee contend on the employee revision
        req.Employee = e;
        repo.Add(req);
        if (!rules.ApprovalNeeded)
        {
            req.Route = ApprovalStage.HR; req.StageIndex = 1; req.Status = RequestStatus.Approved; req.DecidedAt = clock.UtcNow;
            await repo.SaveAsync();
            repo.Add(new ApprovalAction { Kind = Kind, RequestId = req.Id, Actor = me.Email, Action = "AutoApproved", Comment = "policy: no approval needed", At = clock.UtcNow });
            await repo.SaveAsync();
            return;
        }
        await notify.NotifyStageAsync(req, $"{e.FullName}: remote {req.StartDate:yyyy-MM-dd} → {req.EndDate:yyyy-MM-dd} ({req.Days})");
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

    /// <summary>US-RW-004: HR enters remote days after the fact. Approved at once, mandatory reason, approval-trail row and audit entry;
    /// blocked when the attendance period is locked or payroll is Finalized/Paid (same guards as missions).</summary>
    public Task HrEnterAsync(int employeeId, DateTime start, DateTime end, string? weekDays, string? reason, string? entryReason)
        => repo.AtomicAsync(() => HrEnterCoreAsync(employeeId, start, end, weekDays, reason, entryReason));
    private async Task HrEnterCoreAsync(int employeeId, DateTime start, DateTime end, string? weekDays, string? reason, string? entryReason)
    {
        if (!me.Can(Perm.AttManage)) throw new DomainException("err.forbidden");
        if (employeeId == me.EmployeeId) throw new DomainException("err.missionSelf"); // nobody approves their own request
        if (string.IsNullOrWhiteSpace(entryReason)) throw new DomainException("err.reasonRequired");
        var rules = await RulesAsync();
        var e = await repo.FirstOrDefaultAsync(repo.Query<Employee>().Where(x => x.Id == employeeId)) ?? throw new DomainException("err.notFound");
        await EnsureWorkflowAsync();
        var req = RemoteWorkRequest.Create(e, start, end, weekDays, reason, clock.Today, await HolidaysAsync(e, start.Date, end.Date), rules, retroactive: start.Date < clock.Today, enteredBy: me.Email);
        await RequireOpenPeriodAsync(employeeId, req.StartDate, req.EndDate);
        await CheckCapAsync(req, rules);
        await CheckNoConflictAsync(req);
        req.Route = ApprovalStage.HR; req.StageIndex = 1; req.Status = RequestStatus.Approved; req.DecidedAt = clock.UtcNow; req.Comment = entryReason.Trim();
        e.LeaveRequestStamp = Guid.NewGuid().ToString("N");
        req.Employee = e;
        repo.Add(req);
        await repo.SaveAsync();
        repo.Add(new ApprovalAction { Kind = Kind, RequestId = req.Id, Actor = me.Email, Action = "HrEntered", Comment = entryReason.Trim(), At = clock.UtcNow });
        audit.Log("Create", "Remote", req.Id, $"{e.Code} {req.StartDate:yyyy-MM-dd}→{req.EndDate:yyyy-MM-dd} entered by HR{(req.Retroactive ? " retroactively" : "")}; {entryReason.Trim()}");
        await notify.NotifyEmployeeAsync(employeeId, "notif.approved", $"Remote #{req.Id}", "/RemoteWork");
        await repo.SaveAsync();
    }

    /// <summary>US-RW-003: the employee cancels one expanded day before the day; cancelled days free the cap.</summary>
    public Task CancelDayAsync(int requestId, int dayId) => repo.AtomicAsync(async () =>
    {
        var req = await repo.FirstOrDefaultAsync(repo.Query<RemoteWorkRequest>().Where(x => x.Id == requestId)) ?? throw new DomainException("err.notFound");
        if (req.EmployeeId != me.EmployeeId) throw new DomainException("err.forbidden");
        if (req.Status != RequestStatus.Approved && req.Status != RequestStatus.Pending) throw new DomainException("err.notPending");
        req.CancelDay(dayId, clock.Today);
        audit.Log("Update", "Remote", req.Id, $"day {req.ExpandedDays.First(d => d.Id == dayId).Date:yyyy-MM-dd} cancelled by the employee");
        await repo.SaveAsync();
    });

    /// <summary>US-RW-003: manager/HR cancels an approved request with a reason; every remaining day is freed.</summary>
    public Task CancelApprovedAsync(int id, string? reason) => repo.AtomicAsync(async () =>
    {
        if (!me.Can(Perm.AttManage)) throw new DomainException("err.forbidden");
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainException("err.reasonRequired");
        var r = await repo.FirstOrDefaultAsync(repo.Query<RemoteWorkRequest>().Where(x => x.Id == id)) ?? throw new DomainException("err.notFound");
        await RequireOpenPeriodAsync(r.EmployeeId, r.StartDate, r.EndDate);
        r.CancelApproved(reason, clock.UtcNow);
        repo.Add(new ApprovalAction { Kind = Kind, RequestId = r.Id, Actor = me.Email, Action = "Cancelled", Comment = reason!.Trim(), At = clock.UtcNow });
        audit.Log("Cancel", "Remote", r.Id, $"approved remote request cancelled; {reason.Trim()}");
        await notify.NotifyEmployeeAsync(r.EmployeeId, "notif.cancelled", $"Remote #{r.Id}: {reason}", "/RemoteWork");
        await repo.SaveAsync();
    });

    public async Task<List<RemoteRow>> ListAsync(int? employeeId = null, int? departmentId = null, DateTime? from = null, DateTime? to = null, RequestStatus? status = null)
    {
        var ids = await scope.VisibleEmployeeIdsAsync();
        var items = await repo.ToListAsync(repo.Query<RemoteWorkRequest>().Where(m => (ids == null || ids.Contains(m.EmployeeId) || m.EmployeeId == me.EmployeeId)
            && (employeeId == null || m.EmployeeId == employeeId) && (status == null || m.Status == status)
            && (from == null || m.EndDate >= from) && (to == null || m.StartDate <= to)).OrderByDescending(m => m.StartDate).ThenByDescending(m => m.Id));
        return items.Where(m => m.Employee != null && (departmentId == null || m.Employee.DepartmentId == departmentId)).Select(m => new RemoteRow(m,
            new Employee { Id = m.Employee!.Id, Code = m.Employee.Code, FullName = m.Employee.FullName, FullNameAr = m.Employee.FullNameAr },
            m.Employee.Department?.Name, m.Employee.Department?.NameAr)).ToList();
    }

    public static List<List<string>> ExportRows(IEnumerable<RemoteRow> rows, bool ar) =>
        [[ar ? "الكود" : "Code", ar ? "الموظف" : "Employee", ar ? "الإدارة" : "Department", ar ? "من" : "From", ar ? "إلى" : "To", ar ? "الأيام" : "Days", ar ? "النمط" : "Pattern", ar ? "السبب" : "Reason", ar ? "الحالة" : "Status", ar ? "بأثر رجعي" : "Retroactive"],
         .. rows.Select(r => new List<string> { r.Employee.Code, ar && !string.IsNullOrEmpty(r.Employee.FullNameAr) ? r.Employee.FullNameAr : r.Employee.FullName, (ar ? r.DepartmentAr : r.Department) ?? "",
             r.Request.StartDate.ToString("yyyy-MM-dd"), r.Request.EndDate.ToString("yyyy-MM-dd"), r.Request.Days.ToString(CultureInfo.InvariantCulture), r.Request.WeekDays ?? "", r.Request.Reason, r.Request.Status.ToString(), r.Request.Retroactive ? "yes" : "no" })];
}
