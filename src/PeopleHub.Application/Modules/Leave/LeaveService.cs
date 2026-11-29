using PeopleHub.Domain.Entities;
using PeopleHub.Domain.Interfaces;

using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Organization;
using PeopleHub.Application.Modules.Requests;
namespace PeopleHub.Application.Modules.Leave;

public class LeaveService(IRepository repo, AccessScope scope, ICurrentUser me, AuditService audit, NotificationService notify, AppClock clock, WorkflowService flows)
{
    public async Task<List<LeaveTransaction>> TransactionsAsync(int id,int year)
    {
        if (!await scope.CanSeeAsync(id)) throw new DomainException("err.forbidden");
        if(me.EmployeeId!=id&&!me.Can(Perm.LeaveEvidence))return [];
        return await repo.ToListAsync(repo.Query<LeaveTransaction>().Where(x=>x.EmployeeId==id && x.Year==year).OrderByDescending(x=>x.At));
    }
    private void Entry(int employeeId,int typeId,int year,decimal delta,string kind,string reason,int? request=null) => repo.Add(new LeaveTransaction {EmployeeId=employeeId,LeaveTypeId=typeId,Year=year,Delta=delta,Kind=kind,Reason=reason,RequestId=request,Actor=me.Email,At=clock.UtcNow});
    public Task<List<LeaveType>> TypesAsync() => repo.ToListAsync(repo.Query<LeaveType>().OrderBy(t => t.Id));

    /// <summary>Returns balances for the year, creating missing rows from type defaults (with carry-over from the previous year).</summary>
    public async Task<List<LeaveBalance>> BalancesAsync(int employeeId,int year)
    {
        List<LeaveBalance> result=[];
        await repo.AtomicAsync(async()=>result=await BalancesCoreAsync(employeeId,year));
        return result;
    }
    /// <summary>Date accrual is measured at: today inside the balance year, year end for past years, 1 January for future years.</summary>
    private DateTime AccrualDate(int year) => year < clock.Today.Year ? new DateTime(year, 12, 31) : year > clock.Today.Year ? new DateTime(year, 1, 1) : clock.Today;
    private async Task<List<LeaveBalance>> BalancesCoreAsync(int employeeId, int year)
    {
        if (!await scope.CanSeeAsync(employeeId)) throw new DomainException("err.forbidden");
        if(me.EmployeeId!=employeeId&&!me.Can(Perm.LeaveEvidence))throw new DomainException("err.forbidden");
        if(year<1900||year>9998)throw new DomainException("err.required");
        var employee=await repo.FirstOrDefaultAsync(repo.Query<Employee>().Where(e=>e.Id==employeeId))??throw new DomainException("err.notFound");
        var types = await TypesAsync();
        var existing = await repo.ToListAsync(repo.Query<LeaveBalance>().Where(b => b.EmployeeId == employeeId && b.Year == year));
        var prev = await repo.ToListAsync(repo.Query<LeaveBalance>().Where(b => b.EmployeeId == employeeId && b.Year == year - 1));
        var policies = await repo.ToListAsync(repo.Query<LeavePolicy>());
        var allTiers = await repo.ToListAsync(repo.Query<LeaveEntitlementTier>());
        var grade = (await repo.FirstOrDefaultAsync(repo.Query<JobTitle>().Where(j => j.Id == employee.JobTitleId)))?.Grade ?? 0;
        DateTime? exitAt = employee.IsWorking ? null : (await repo.ToListAsync(repo.Query<StatusHistory>().Where(h => h.EmployeeId == employeeId && (h.To == EmployeeStatus.Resigned || h.To == EmployeeStatus.Terminated || h.To == EmployeeStatus.Retired)))).OrderByDescending(h => h.At).Select(h => (DateTime?)h.At).FirstOrDefault();
        Func<LeavePolicy?, LeavePolicyRules.Who?> whoOf = p => p == null ? null : new LeavePolicyRules.Who(LeavePolicyRules.GroupEligible(p, (int)employee.EmploymentType, grade, employee.BranchId), exitAt, employee.Status == EmployeeStatus.OnLeave);
        var created = false;
        var addedTypes=new HashSet<int>();
        foreach (var t in types.Where(t => t.DeductsBalance && existing.All(b => b.LeaveTypeId != t.Id)))
        {
            var p = prev.FirstOrDefault(b => b.LeaveTypeId == t.Id);
            var nb = p != null ? LeaveBalance.Rollover(p, t) : new LeaveBalance { EmployeeId = employeeId, LeaveTypeId = t.Id, Year = year, Entitled = t.DefaultDays };
            var policyDays = LeavePolicyRules.OpeningDays(policies.FirstOrDefault(x => x.LeaveTypeId == t.Id), allTiers.Where(x => x.LeaveTypeId == t.Id).ToList(), t.DefaultDays, employee.HireDate, employee.BirthDate, year, whoOf(policies.FirstOrDefault(x => x.LeaveTypeId == t.Id)));
            if (policyDays != null) nb.Entitled = policyDays.Value;
            var accruedOpen = LeavePolicyRules.MonthlyAccrued(policies.FirstOrDefault(x => x.LeaveTypeId == t.Id), allTiers.Where(x => x.LeaveTypeId == t.Id).ToList(), t.DefaultDays, employee.HireDate, employee.BirthDate, AccrualDate(year), whoOf(policies.FirstOrDefault(x => x.LeaveTypeId == t.Id)));
            if (accruedOpen != null) nb.Entitled = accruedOpen.Value;
            nb.LeaveType = t;
            repo.Add(nb); existing.Add(nb); created = true; addedTypes.Add(t.Id);
            Entry(employeeId,t.Id,year,nb.Remaining,"Opening","Annual entitlement and carry-forward");
        }
        foreach (var b in existing)
            if (!await repo.AnyAsync(repo.Query<LeaveTransaction>().Where(x=>x.EmployeeId==employeeId && x.LeaveTypeId==b.LeaveTypeId && x.Year==year)) && !addedTypes.Contains(b.LeaveTypeId))
            {Entry(employeeId,b.LeaveTypeId,year,b.Remaining,"Baseline","Pre-upgrade balance; earlier transactions unknown");created=true;}
        // ADR-0022 unit 3c: monthly accrual only ever adds; carry-forward expiry removes the unused carried part once. Both are idempotent and ledgered.
        foreach (var b in existing)
        {
            var pol = policies.FirstOrDefault(x => x.LeaveTypeId == b.LeaveTypeId);
            var tiers = allTiers.Where(x => x.LeaveTypeId == b.LeaveTypeId).ToList();
            var defDays = types.First(x => x.Id == b.LeaveTypeId).DefaultDays;
            var acc = LeavePolicyRules.MonthlyAccrued(pol, tiers, defDays, employee.HireDate, employee.BirthDate, AccrualDate(year), whoOf(pol));
            if (acc != null && acc.Value > b.Entitled) { var d = acc.Value - b.Entitled; b.Entitled = acc.Value; Entry(employeeId, b.LeaveTypeId, year, d, "Accrual", "Monthly accrual (illustrative policy, not legally validated)"); created = true; }
            var lapse = LeavePolicyRules.ExpiredCarry(pol, b.CarriedOver, b.Used, year, clock.Today);
            if (lapse > 0) { b.CarriedOver -= lapse; Entry(employeeId, b.LeaveTypeId, year, -lapse, "Expiry", "Unused carried-over days lapsed (illustrative policy, not legally validated)"); created = true; }
        }
        if (created) {employee.LeaveRequestStamp=Guid.NewGuid().ToString("N");await repo.SaveAsync();}
        return existing.OrderBy(b => b.LeaveTypeId).ToList();
    }

    public Task RequestAsync(int typeId, DateTime start, DateTime end, string? reason, string? document, string? attToken = null, string? partOfDay = null, decimal? hours = null) => repo.AtomicAsync(()=>RequestCoreAsync(typeId,start,end,reason,document,attToken,partOfDay,hours));
    private async Task RequestCoreAsync(int typeId, DateTime start, DateTime end, string? reason, string? document, string? attToken = null, string? partOfDay = null, decimal? hours = null)
    {
        var e = await repo.FirstOrDefaultAsync(repo.Query<Employee>().Where(x => x.Id == (me.EmployeeId ?? -1))) ?? throw new DomainException("err.forbidden");
        var type = await repo.FirstOrDefaultAsync(repo.Query<LeaveType>().Where(t => t.Id == typeId)) ?? throw new DomainException("err.notFound");
        var balance = (await BalancesAsync(e.Id, start.Year)).FirstOrDefault(b => b.LeaveTypeId == typeId);
        var assignments=await repo.ToListAsync(repo.Query<EmployeeAssignment>().Where(x=>x.EmployeeId==e.Id));
        var holidays = (await repo.ToListAsync(repo.Query<Holiday>())).Where(h=>HolidayCalendar.Applies(h,e,h.Date,assignments)).Select(h => h.Date);
        // Part-day units follow an enabled policy only (ADR-0022): without one the type stays whole days.
        var pol = await repo.FirstOrDefaultAsync(repo.Query<LeavePolicy>().Where(x => x.LeaveTypeId == typeId && x.Enabled));
        var req = LeaveRequest.Create(e, type, balance, start, end, reason, document, clock.Today, holidays, partOfDay, hours, pol?.AllowHalfDay == true, pol?.AllowHourly == true, pol?.HoursPerDay ?? 8);
        var worked = await repo.ToListAsync(repo.Query<AttendanceRecord>().Where(a => a.EmployeeId == e.Id && a.Date >= start.Date && a.Date <= end.Date));
        if (LeaveRequest.ConflictsWithAttendance(worked, start, end, req.Days)) throw new DomainException("err.attendanceConflict");
        await flows.RouteRequestAsync("Leave",req,e,req.Days,!type.IsPaid);
        var mine = await repo.ToListAsync(repo.Query<LeaveRequest>().Where(l => l.EmployeeId == e.Id));
        if (mine.Any(req.Overlaps)) throw new DomainException("err.overlap");
        e.LeaveRequestStamp=Guid.NewGuid().ToString("N"); // concurrent requests for one employee contend on the employee revision
        req.Employee = e; req.AttachmentToken = attToken; req.AttachmentName = attToken == null ? null : document;
        repo.Add(req);
        await notify.NotifyStageAsync(req, $"{e.FullName}: {type.Name} {start:yyyy-MM-dd} → {end:yyyy-MM-dd} ({req.Days}{(req.PartOfDay != null ? " " + req.PartOfDay : req.Hours != null ? " " + req.Hours + "h" : "")})");
        await repo.SaveAsync();
        flows.RecordAutoApprovals("Leave",req);
        await repo.SaveAsync();
    }

    public Task CancelApprovedAsync(int requestId,string? reason=null) => repo.AtomicAsync(()=>CancelApprovedCoreAsync(requestId,reason));
    private async Task CancelApprovedCoreAsync(int requestId, string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainException("err.reasonRequired");
        var l = await repo.FirstOrDefaultAsync(repo.Query<LeaveRequest>().Where(x => x.Id == requestId)) ?? throw new DomainException("err.notFound");
        if (l.EmployeeId != me.EmployeeId && !me.Can(Perm.LeaveAdmin)) throw new DomainException("err.forbidden");
        var bal = await repo.FirstOrDefaultAsync(repo.Query<LeaveBalance>().Where(b => b.EmployeeId == l.EmployeeId && b.LeaveTypeId == l.LeaveTypeId && b.Year == l.StartDate.Year));
        if(l.LeaveType?.DeductsBalance==true && bal!=null) {
            if (!await repo.AnyAsync(repo.Query<LeaveTransaction>().Where(x=>x.EmployeeId==l.EmployeeId && x.LeaveTypeId==l.LeaveTypeId && x.Year==l.StartDate.Year))) Entry(l.EmployeeId,l.LeaveTypeId,l.StartDate.Year,bal.Remaining,"Baseline","Pre-upgrade balance; earlier transactions unknown");
        }
        l.CancelApproved(bal, clock.Today, clock.UtcNow);
        if(l.LeaveType?.DeductsBalance==true) Entry(l.EmployeeId,l.LeaveTypeId,l.StartDate.Year,l.Days,"Cancellation",reason!,l.Id);
        await notify.NotifyEmployeeAsync(l.EmployeeId,"notif.cancelled",$"Leave #{l.Id}: {reason}","/Leave");
        if(l.Employee?.ManagerId is {} manager) await notify.NotifyEmployeeAsync(manager,"notif.cancelled",$"Leave #{l.Id}: {reason}","/Requests");
        repo.Add(new ApprovalAction { Kind = "Leave", RequestId = l.Id, Actor = me.Email, Action = "Cancelled", Comment=reason!.Trim(), At = clock.UtcNow });
        audit.Log("Cancel", "Leave", l.Id, $"approved leave cancelled, {l.Days} days restored");
        await repo.SaveAsync();
    }

    public Task AdjustBalanceAsync(int employeeId, int typeId, int year, decimal entitled, string? reason) => repo.AtomicAsync(()=>AdjustBalanceCoreAsync(employeeId,typeId,year,entitled,reason));
    private async Task AdjustBalanceCoreAsync(int employeeId, int typeId, int year, decimal entitled, string? reason)
    {
        if (!me.Can(Perm.LeaveAdmin)) throw new DomainException("err.forbidden");
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainException("err.reasonRequired");
        if (entitled < 0 || entitled > 90) throw new DomainException("err.balance");
        var b = (await BalancesAsync(employeeId, year)).FirstOrDefault(x => x.LeaveTypeId == typeId) ?? throw new DomainException("err.notFound");
        if (entitled + b.CarriedOver < b.Used) throw new DomainException("err.balance");
        audit.Log("Update", "LeaveBalance", $"{employeeId}/{typeId}/{year}", $"entitled {b.Entitled} -> {entitled}; {reason}");
        Entry(employeeId,typeId,year,entitled-b.Entitled,"Adjustment",reason!.Trim());
        b.Entitled = entitled;
        await repo.SaveAsync();
    }

    public async Task<List<(Employee Employee, LeaveRequest Leave)>> OnLeaveAsync(DateTime date)
    {
        var ids = await scope.VisibleEmployeeIdsAsync();
        var ls = await repo.ToListAsync(repo.Query<LeaveRequest>().Where(l => l.Status == RequestStatus.Approved && l.StartDate <= date && l.EndDate >= date && (ids == null || ids.Contains(l.EmployeeId))));
        return ls.Where(l => l.Employee != null).Select(l =>
        {
            var employee=l.Employee!;
            var canEvidence=me.EmployeeId==l.EmployeeId||me.Can(Perm.LeaveEvidence);
            var visible=new LeaveRequest{Id=l.Id,EmployeeId=l.EmployeeId,StartDate=l.StartDate,EndDate=l.EndDate,Days=l.Days,Status=l.Status,LeaveType=new LeaveType{Name=canEvidence?l.LeaveType?.Name??"":"Private leave",NameAr=canEvidence?l.LeaveType?.NameAr??"":"إجازة خاصة"}};
            return (new Employee{Id=employee.Id,Code=employee.Code,FullName=employee.FullName,FullNameAr=employee.FullNameAr},visible);
        }).ToList();
    }
}
