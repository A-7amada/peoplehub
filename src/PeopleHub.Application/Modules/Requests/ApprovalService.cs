using PeopleHub.Domain.Entities;
using PeopleHub.Domain.Interfaces;

using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Platform;
namespace PeopleHub.Application.Modules.Requests;

public record RequestRow(string Kind, int Id, Employee Employee, string TypeName, string TypeNameAr, string Detail,
    RequestStatus Status, string? Stage, string Route, int StageIndex, DateTime CreatedAt, string? Comment, bool CanAct, bool CanCancel, string? AttachmentToken, string? AttachmentName,
    List<ApprovalAction> History,string? WorkflowRevisionHash=null,bool ApprovalCommentRequired=false,string? AssignedTo=null,int GroupRequired=0,int GroupVotes=0,int[]? PendingSeats=null);

// Advance history needs identity labels, not the tracked employee's private profile or routing evidence.
public record AdvanceRow(int Id,int EmployeeId,Employee Employee,decimal Amount,int Installments,int StartYear,int StartMonth,decimal Paid,string Reason,RequestStatus Status)
{
    public decimal Monthly => Installments>0?Math.Round(Amount/Installments,2):0;
    public decimal Remaining => Amount-Paid;
}

public partial class ApprovalService(IRepository repo, AccessScope scope, ICurrentUser me, AuditService audit, NotificationService notify, AppClock clock, WorkflowService flows, DelegationService delegations)
{
    public static readonly string[] Kinds = ["Leave", "Overtime", "Correction", "Advance", "Mission", "Remote"];

    private List<(int FromEmployeeId, string[] Roles)>? _deleg;
    private List<ApprovalAssignment> _assignments=[];
    private HashSet<int> _activeUsers=[];
    private List<AppUser> _users=[];private List<Employee> _employees=[];private List<ApprovalVote> _votes=[];
    private async Task EnsureDelegationsAsync(){_users=await repo.ToListAsync(repo.Query<AppUser>());_employees=await repo.ToListAsync(repo.Query<Employee>());_votes=await repo.ToListAsync(repo.Query<ApprovalVote>());_deleg=await delegations.ActiveToMeAsync();_assignments=await repo.ToListAsync(repo.Query<ApprovalAssignment>());var working=(await repo.ToListAsync(repo.Query<Employee>())).Where(e=>e.IsWorking).Select(e=>e.Id).ToHashSet();_activeUsers=(await repo.ToListAsync(repo.Query<AppUser>().Where(u=>u.IsActive))).Where(u=>u.EmployeeId==null||working.Contains(u.EmployeeId.Value)).Select(u=>u.Id).ToHashSet();}
    private ApprovalAssignment? Assigned(Approvable a)=>_assignments.Where(x=>x.Kind==KindOf(a)&&x.RequestId==a.Id&&x.StageIndex==a.StageIndex&&x.ParticipantEmployeeId==null).OrderByDescending(x=>x.Id).FirstOrDefault();
    private static string KindOf(Approvable a)=>a switch{LeaveRequest=>"Leave",OvertimeRequest=>"Overtime",AttendanceCorrection=>"Correction",AdvanceRequest=>"Advance",MissionRequest=>"Mission",RemoteWorkRequest=>"Remote",_=>""};

    private int? GroupSeat(Approvable a)=>_users.FirstOrDefault(u=>u.Id==me.UserId&&u.EmployeeId==me.EmployeeId) is {} user?ApprovalGroups.SeatFor(KindOf(a),a,user,(_deleg??[]).Select(d=>d.FromEmployeeId),_votes,_assignments,_users,_employees):null;

    private bool CanLeaveEvidence(Approvable a)=>a is not LeaveRequest||a.EmployeeId==me.EmployeeId||me.Can(Perm.LeaveEvidence);

    private bool CanActOn(Approvable a)
    {
        if (a.Status != RequestStatus.Pending || a.CurrentStage is not { } stage) return false;
        if (a.EmployeeId == me.EmployeeId) return false; // nobody approves their own request
        if(ApprovalStage.Group(stage)!=null)return GroupSeat(a)!=null;
        if (me.IsInRole(Roles.SystemAdmin)) return true;
        if(Assigned(a) is {} assigned)return assigned.ToUserId==me.UserId && _activeUsers.Contains(me.UserId);
        if(ApprovalStage.EmployeeId(stage) is {} resolved)
            return _activeUsers.Contains(me.UserId)&&(me.EmployeeId==resolved||(_deleg??[]).Any(d=>d.FromEmployeeId==resolved));
        if (stage == ApprovalStage.Manager ? a.Employee?.ManagerId != null && a.Employee.ManagerId == me.EmployeeId : stage.Split('|').Any(me.IsInRole)) return true;
        // delegated rights: the delegator would have been allowed to act on this step
        foreach (var d in _deleg ?? [])
            if (stage == ApprovalStage.Manager ? a.Employee?.ManagerId == d.FromEmployeeId : stage.Split('|').Intersect(d.Roles).Any()) return true;
        return false;
    }

    public async Task<List<RequestRow>> ListAsync(string? kind, RequestStatus? status, bool inboxOnly)
    {
        var ids = await scope.VisibleEmployeeIdsAsync();
        await EnsureDelegationsAsync();
        bool Vis(Approvable a) => ids == null || ids.Contains(a.EmployeeId) || CanActOn(a);
        var items = new List<(string Kind, Approvable A, string T, string TAr, string Detail)>();
        if (kind is null or "Leave")
            items.AddRange((await repo.ToListAsync(repo.Query<LeaveRequest>())).Where(Vis).Select(l => ("Leave", (Approvable)l, CanLeaveEvidence(l)?l.LeaveType?.Name??"":"Private leave",CanLeaveEvidence(l)?l.LeaveType?.NameAr??"":"إجازة خاصة",
                $"{l.StartDate:yyyy-MM-dd} → {l.EndDate:yyyy-MM-dd} · {l.Days}")));
        if (kind is null or "Overtime")
            items.AddRange((await repo.ToListAsync(repo.Query<OvertimeRequest>())).Where(Vis).Select(o => ("Overtime", (Approvable)o, "", "", $"{o.Date:yyyy-MM-dd} · {o.Hours}h × {o.Multiplier} · {o.Reason}")));
        if (kind is null or "Correction")
            items.AddRange((await repo.ToListAsync(repo.Query<AttendanceCorrection>())).Where(Vis).Select(c => ("Correction", (Approvable)c, "", "",
                $"{c.Date:yyyy-MM-dd} · {c.OldCheckIn:HH:mm}-{c.OldCheckOut:HH:mm} → {c.NewCheckIn:HH:mm}-{c.NewCheckOut:HH:mm} · {c.Reason}")));
        if (kind is null or "Mission")
            items.AddRange((await repo.ToListAsync(repo.Query<MissionRequest>())).Where(Vis).Select(m => ("Mission", (Approvable)m, "", "", $"{m.StartDate:yyyy-MM-dd} → {m.EndDate:yyyy-MM-dd} · {m.Days}{(m.PartOfDay != null ? " " + m.PartOfDay : "")} · {m.Destination} · {m.Purpose}")));
        if (kind is null or "Remote")
            items.AddRange((await repo.ToListAsync(repo.Query<RemoteWorkRequest>())).Where(Vis).Select(m => ("Remote", (Approvable)m, "", "", $"{m.StartDate:yyyy-MM-dd} → {m.EndDate:yyyy-MM-dd} · {m.Days}{(m.WeekDays != null ? " · " + m.WeekDays : "")} · {m.Reason}")));
        if (kind is null or "Advance")
            items.AddRange((await repo.ToListAsync(repo.Query<AdvanceRequest>())).Where(Vis).Select(a => ("Advance", (Approvable)a, "", "", $"{a.Amount:N0} / {a.Installments}")));

        var requiredComments=await flows.RequiredApprovalCommentsAsync();
        var actions = (await repo.ToListAsync(repo.Query<ApprovalAction>().OrderBy(x => x.At))).ToLookup(x => (x.Kind, x.RequestId));
        var rows = items.Select(i => new RequestRow(i.Kind, i.A.Id, new Employee{Id=i.A.EmployeeId,Code=i.A.Employee!.Code,FullName=i.A.Employee.FullName,FullNameAr=i.A.Employee.FullNameAr}, i.T, i.TAr, i.Detail, i.A.Status, i.A.CurrentStage, i.A.Route, i.A.StageIndex,
                i.A.CreatedAt, CanLeaveEvidence(i.A)?i.A.Comment:null, CanActOn(i.A), i.A.Status == RequestStatus.Pending && (i.A.EmployeeId == me.EmployeeId || me.Can(Perm.LeaveAdmin)), CanLeaveEvidence(i.A)?i.A.AttachmentToken:null, CanLeaveEvidence(i.A)?i.A.AttachmentName:null,
                CanLeaveEvidence(i.A)?actions[(i.Kind, i.A.Id)].ToList():[],i.A.WorkflowRevisionHash,requiredComments.Contains(i.Kind),Assigned(i.A)?.ToEmail,ApprovalStage.Group(i.A.CurrentStage)?.Required??0,_votes.Count(v=>v.Kind==i.Kind&&v.RequestId==i.A.Id&&v.StageIndex==i.A.StageIndex),ApprovalStage.Group(i.A.CurrentStage)?.Employees.Where(id=>!_votes.Any(v=>v.Kind==i.Kind&&v.RequestId==i.A.Id&&v.StageIndex==i.A.StageIndex&&v.ParticipantEmployeeId==id)).ToArray()))
            .Where(r => status == null || r.Status == status)
            .Where(r => !inboxOnly || r.CanAct)
            .OrderByDescending(r => r.CreatedAt).ToList();
        return rows;
    }

    public async Task<int> PendingForMeAsync() => (await ListAsync(null, RequestStatus.Pending, true)).Count;

    private async Task<Approvable> LoadAsync(string kind, int id) { await EnsureDelegationsAsync(); return await LoadCoreAsync(kind, id); }
    private async Task<Approvable> LoadCoreAsync(string kind, int id) => (kind switch
    {
        "Leave" => await repo.FirstOrDefaultAsync(repo.Query<LeaveRequest>().Where(x => x.Id == id)) as Approvable,
        "Overtime" => await repo.FirstOrDefaultAsync(repo.Query<OvertimeRequest>().Where(x => x.Id == id)),
        "Correction" => await repo.FirstOrDefaultAsync(repo.Query<AttendanceCorrection>().Where(x => x.Id == id)),
        "Advance" => await repo.FirstOrDefaultAsync(repo.Query<AdvanceRequest>().Where(x => x.Id == id)),
        "Mission" => await repo.FirstOrDefaultAsync(repo.Query<MissionRequest>().Where(x => x.Id == id)),
        "Remote" => await repo.FirstOrDefaultAsync(repo.Query<RemoteWorkRequest>().Where(x => x.Id == id)),
        _ => null
    }) ?? throw new DomainException("err.notFound");

    public Task ApproveAsync(string kind, int id, string? comment) => repo.AtomicAsync(()=>ApproveCoreAsync(kind,id,comment));
    private async Task ApproveCoreAsync(string kind, int id, string? comment)
    {
        var a = await LoadAsync(kind, id);
        if (!CanActOn(a)) throw new DomainException("err.forbidden");
        if(comment?.Length>2000 || ((await flows.RequiredApprovalCommentsAsync()).Contains(kind)&&string.IsNullOrWhiteSpace(comment)))throw new DomainException("err.reasonRequired");
        var stage = a.CurrentStage!;
        var advance=true;
        if(ApprovalStage.Group(stage) is {} group)
        {
            var seat=GroupSeat(a)??throw new DomainException("err.forbidden");
            repo.Add(new ApprovalVote{Kind=kind,RequestId=id,StageIndex=a.StageIndex,ParticipantEmployeeId=seat,ActorEmployeeId=me.EmployeeId!.Value,ActorUserId=me.UserId,At=clock.UtcNow});
            advance=_votes.Count(v=>v.Kind==kind&&v.RequestId==id&&v.StageIndex==a.StageIndex)+1>=group.Required;
            a.AssignmentStamp=Guid.NewGuid().ToString("N");
        }
        var done = advance&&a.ApproveStage(clock.UtcNow);
        repo.Add(new ApprovalAction { Kind = kind, RequestId = id, Actor = me.Email, Action = $"Approved:{stage}", Comment = comment?.Trim(), At = clock.UtcNow });
        audit.Log("Approve", kind, id, $"stage {stage}{(done ? " (final)" : "")}");
        var name = a.Employee?.FullName ?? "";
        if (done)
        {
            await ApplyAsync(a);
            await notify.NotifyEmployeeAsync(a.EmployeeId, "notif.approved", $"{kind} #{id}", "/Requests");
        }
        else if(advance) await notify.NotifyStageAsync(a, $"{name}: {kind} #{id}");
        await repo.SaveAsync();
    }

    public Task RejectAsync(string kind,int id,string? comment)=>repo.AtomicAsync(()=>RejectCoreAsync(kind,id,comment));
    private async Task RejectCoreAsync(string kind, int id, string? comment)
    {
        var a = await LoadAsync(kind, id);
        if (!CanActOn(a)) throw new DomainException("err.forbidden");
        if(comment?.Length>2000)throw new DomainException("err.required");
        var stage=a.CurrentStage;
        a.RejectRequest(comment, clock.UtcNow);
        repo.Add(new ApprovalAction { Kind = kind, RequestId = id, Actor = me.Email, Action = $"Rejected:{stage}", Comment = comment, At = clock.UtcNow });
        audit.Log("Reject", kind, id, comment ?? "");
        await notify.NotifyEmployeeAsync(a.EmployeeId, "notif.rejected", $"{kind} #{id}: {comment}", "/Requests");
        await repo.SaveAsync();
    }

    public Task CancelAsync(string kind,int id)=>repo.AtomicAsync(()=>CancelCoreAsync(kind,id));
    private async Task CancelCoreAsync(string kind, int id)
    {
        var a = await LoadAsync(kind, id);
        if (a.EmployeeId != me.EmployeeId && !me.Can(Perm.LeaveAdmin)) throw new DomainException("err.forbidden");
        a.CancelRequest(clock.UtcNow);
        repo.Add(new ApprovalAction { Kind = kind, RequestId = id, Actor = me.Email, Action = "Cancelled", At = clock.UtcNow });
        audit.Log("Cancel", kind, id, "pending request cancelled");
        await repo.SaveAsync();
    }

    /// <summary>Side effects once the last stage is approved.</summary>
    private async Task ApplyAsync(Approvable a)
    {
        switch (a)
        {
            case LeaveRequest l:
                var bal = await repo.FirstOrDefaultAsync(repo.Query<LeaveBalance>().Where(b => b.EmployeeId == l.EmployeeId && b.LeaveTypeId == l.LeaveTypeId && b.Year == l.StartDate.Year));
                if(l.LeaveType?.DeductsBalance==true && bal!=null && !await repo.AnyAsync(repo.Query<LeaveTransaction>().Where(x=>x.EmployeeId==l.EmployeeId && x.LeaveTypeId==l.LeaveTypeId && x.Year==l.StartDate.Year)))
                    repo.Add(new LeaveTransaction {EmployeeId=l.EmployeeId,LeaveTypeId=l.LeaveTypeId,Year=l.StartDate.Year,Delta=bal.Remaining,Kind="Baseline",Reason="Pre-upgrade balance; earlier transactions unknown",Actor=me.Email,At=clock.UtcNow});
                l.ApplyToBalance(bal);
                if(l.LeaveType?.DeductsBalance==true) repo.Add(new LeaveTransaction {EmployeeId=l.EmployeeId,LeaveTypeId=l.LeaveTypeId,Year=l.StartDate.Year,RequestId=l.Id,Delta=-l.Days,Kind="Approved",Reason="Final approval",Actor=me.Email,At=clock.UtcNow});
                audit.Log("Update", "LeaveBalance", l.EmployeeId, $"-{l.Days} days ({l.LeaveType?.Name})");
                break;
            case AttendanceCorrection c:
                c.Employee!.LeaveRequestStamp=Guid.NewGuid().ToString("N");
                if(await repo.AnyAsync(repo.Query<AttendancePeriodLock>().Where(x=>x.EmployeeId==c.EmployeeId && x.Year==c.Date.Year && x.Month==c.Date.Month))) throw new DomainException("err.attendanceLocked");
                var rec = await repo.FirstOrDefaultAsync(repo.Query<AttendanceRecord>().Where(r => r.EmployeeId == c.EmployeeId && r.Date == c.Date));
                var history=await repo.ToListAsync(repo.Query<EmployeeAssignment>().Where(x=>x.EmployeeId==c.EmployeeId));var overrides=await repo.ToListAsync(repo.Query<EmployeeShiftDay>().Where(x=>x.EmployeeId==c.EmployeeId));var shiftId=ShiftCalendar.ShiftId(c.Employee!,c.Date,history,overrides);
                var shift = (await repo.ToListAsync(repo.Query<Shift>())).FirstOrDefault(s => s.Id == shiftId) ?? (await repo.ToListAsync(repo.Query<Shift>())).First();
                var isNew = rec == null;
                rec ??= new AttendanceRecord { EmployeeId = c.EmployeeId, Date = c.Date };
                var before = $"{rec.CheckIn:HH:mm}-{rec.CheckOut:HH:mm}";
                var beforeIn=rec.CheckIn;var beforeOut=rec.CheckOut;
                rec.CheckIn = c.NewCheckIn; rec.CheckOut = c.NewCheckOut; rec.Source = AttendanceSource.Manual; rec.IsExcused = false; rec.ExcuseNote = null;
                rec.Recompute(shift,null,await PeopleHub.Application.Common.ShiftCalendar.RulesAsync(repo,(await repo.FirstOrDefaultAsync(repo.Query<Employee>().Where(x=>x.Id==c.EmployeeId)))?.EmploymentType??EmploymentType.FullTime));
                if (isNew) repo.Add(rec);
                repo.Add(AttendanceEvidence.Capture(rec,"ApprovedCorrection",me.Email,clock.UtcNow,c.Reason,beforeIn,beforeOut,c.Id));
                audit.Log("Correct", "Attendance", $"{c.Employee!.Code}/{c.Date:yyyy-MM-dd}", $"{before} -> {c.NewCheckIn:HH:mm}-{c.NewCheckOut:HH:mm}; {c.Reason}");
                break;
            case RemoteWorkRequest rw: // US-RW-003: the monthly cap is re-checked when the last stage approves
                var rwrules = PeopleHub.Application.Modules.Attendance.RemoteWorkService.ParseRules(await repo.ToListAsync(repo.Query<AppSetting>().Where(x => x.Key.StartsWith("Remote."))));
                var rwover = await repo.FirstOrDefaultAsync(repo.Query<RemoteWorkEligibility>().Where(x => x.EmployeeId == rw.EmployeeId && x.RevokedAt == null));
                var rwcap = rwover?.MaxDaysPerMonth ?? rwrules.MaxDaysPerMonth;
                var rwmine = await repo.ToListAsync(repo.Query<RemoteWorkDay>().Where(d => d.Request!.EmployeeId == rw.EmployeeId && d.RequestId != rw.Id && !d.Cancelled && (d.Request.Status == RequestStatus.Pending || d.Request.Status == RequestStatus.Approved)));
                var rwdays = await repo.ToListAsync(repo.Query<RemoteWorkDay>().Where(d => d.RequestId == rw.Id && !d.Cancelled));
                foreach (var g in rwdays.GroupBy(d => (d.Date.Year, d.Date.Month)))
                    if (rwmine.Count(d => d.Date.Year == g.Key.Year && d.Date.Month == g.Key.Month) + g.Count() > rwcap) throw new DomainException("err.remoteCap");
                break;
        }
    }

    public Task RequestAdvanceAsync(decimal amount,int installments,int startYear,int startMonth,string? reason)=>repo.AtomicAsync(()=>RequestAdvanceCoreAsync(amount,installments,startYear,startMonth,reason));
    private async Task RequestAdvanceCoreAsync(decimal amount, int installments, int startYear, int startMonth, string? reason)
    {
        var e = await repo.FirstOrDefaultAsync(repo.Query<Employee>().Where(x => x.Id == (me.EmployeeId ?? -1))) ?? throw new DomainException("err.forbidden");
        if (await repo.AnyAsync(repo.Query<AdvanceRequest>().Where(x => x.EmployeeId == e.Id && (x.Status == RequestStatus.Pending || (x.Status == RequestStatus.Approved && x.Paid < x.Amount)))))
            throw new DomainException("err.advanceOpen");
        if(!e.IsWorking||startYear*12+startMonth<clock.Today.Year*12+clock.Today.Month||reason?.Length>2000)throw new DomainException("err.required");
        var adv = AdvanceRequest.Create(e, amount, installments, startYear, startMonth, reason);
        e.LeaveRequestStamp=Guid.NewGuid().ToString("N");
        await flows.RouteRequestAsync("Advance",adv,e,amount);
        adv.Employee = e;
        repo.Add(adv);
        await notify.NotifyStageAsync(adv, $"{e.FullName}: {amount:N0}");
        await repo.SaveAsync();
        flows.RecordAutoApprovals("Advance",adv);
        await repo.SaveAsync();
    }

    public Task SettleAdvanceAsync(int id)=>repo.AtomicAsync(async()=>
    {
        if (!me.Can(Perm.AdvManage)) throw new DomainException("err.forbidden");
        var a = await repo.FirstOrDefaultAsync(repo.Query<AdvanceRequest>().Where(x => x.Id == id)) ?? throw new DomainException("err.notFound");
        var left = a.Remaining;
        a.Settle();
        audit.Log("Settle", "Advance", id, $"early settlement of {left:N2}");
        await repo.SaveAsync();
    });

    public Task CancelUnpaidAdvanceAsync(int id)=>repo.AtomicAsync(async()=>
    {
        if (!me.Can(Perm.AdvManage)) throw new DomainException("err.forbidden");
        var a = await repo.FirstOrDefaultAsync(repo.Query<AdvanceRequest>().Where(x => x.Id == id)) ?? throw new DomainException("err.notFound");
        var amount = a.Amount;
        var openRunLine = await repo.AnyAsync(repo.Query<PayrollLine>().Where(l => l.EmployeeId == a.EmployeeId && l.AdvanceInstallment > 0 && repo.Query<PayrollRun>().Any(r => r.Id == l.RunId && r.Status != PayrollStatus.Finalized && r.Status != PayrollStatus.Paid && r.Year * 12 + r.Month >= a.StartYear * 12 + a.StartMonth)));
        if (openRunLine) throw new DomainException("err.payrollState");
        a.CancelUnpaid();
        audit.Log("CancelUnpaid", "Advance", id, $"approved advance of {amount:N2} withdrawn before any deduction");
        await repo.SaveAsync();
    });

    public async Task<List<AdvanceRow>> AdvancesAsync()
    {
        var ids = await scope.VisibleEmployeeIdsAsync();
        var requests = await repo.ToListAsync(repo.Query<AdvanceRequest>().Where(a=>ids==null||ids.Contains(a.EmployeeId)).OrderByDescending(a=>a.CreatedAt));
        return requests.Select(a=>new AdvanceRow(a.Id,a.EmployeeId,new Employee{Id=a.EmployeeId,Code=a.Employee!.Code,FullName=a.Employee.FullName,FullNameAr=a.Employee.FullNameAr},a.Amount,a.Installments,a.StartYear,a.StartMonth,a.Paid,a.Reason,a.Status)).ToList();
    }
}
