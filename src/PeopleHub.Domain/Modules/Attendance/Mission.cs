namespace PeopleHub.Domain.Entities;

/// <summary>MIS-001..006: an official mission (مأمورية). Approved mission working days count as present, never absent and never late,
/// so attendance and payroll do not deduct them. Settings are per company (AppSetting "Mission.*") and read as <see cref="MissionRules"/>.</summary>
public record MissionRules(decimal AllowancePerDay = 0m, bool AllowRetroactiveByHr = true, bool AllowHalfDay = true, bool CountsAsOvertime = false);

public class MissionRequest : Approvable
{
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public string Destination { get; set; } = "";
    public string Purpose { get; set; } = "";
    /// <summary>"AM" or "PM" for a half-day mission; null for whole days.</summary>
    public string? PartOfDay { get; set; }
    /// <summary>Working days the mission covers (0.5 for a half-day mission), counted when the request was made.</summary>
    public decimal Days { get; set; }
    /// <summary>True when HR entered the mission after the fact.</summary>
    public bool Retroactive { get; set; }
    public string? EnteredBy { get; set; }
    public string? CancelReason { get; set; }

    public static MissionRequest Create(Employee e, DateTime start, DateTime end, string? destination, string? purpose, string? partOfDay,
        DateTime today, IEnumerable<DateTime>? holidays, MissionRules? rules = null, bool retroactive = false, string? enteredBy = null)
    {
        rules ??= new MissionRules();
        if (!e.IsWorking) throw new DomainException("err.terminated");
        if (string.IsNullOrWhiteSpace(destination) || string.IsNullOrWhiteSpace(purpose)) throw new DomainException("err.required");
        if (destination.Length > 200 || purpose.Length > 2000) throw new DomainException("err.required");
        if (end.Date < start.Date) throw new DomainException("err.dates");
        if (start.Date < e.HireDate.Date) throw new DomainException("err.beforeHire");
        if (start.Date < today.Date && !retroactive) throw new DomainException("err.past");
        var days = AttendanceCalculator.CountWorkingDays(start, end, holidays);
        if (days == 0) throw new DomainException("err.noWorkingDays");
        partOfDay = string.IsNullOrWhiteSpace(partOfDay) || partOfDay == "Full" ? null : partOfDay.Trim().ToUpperInvariant();
        decimal size = days;
        if (partOfDay != null)
        {
            if (partOfDay is not ("AM" or "PM")) throw new DomainException("err.partialInvalid");
            if (start.Date != end.Date || days != 1) throw new DomainException("err.partialOneDay");
            if (!rules.AllowHalfDay) throw new DomainException("err.partialNotAllowed");
            size = 0.5m;
        }
        return new MissionRequest { EmployeeId = e.Id, StartDate = start.Date, EndDate = end.Date, Destination = destination.Trim(), Purpose = purpose.Trim(),
            PartOfDay = partOfDay, Days = size, Retroactive = retroactive, EnteredBy = enteredBy, Route = BuildRoute(e, ApprovalStage.HR) };
    }

    /// <summary>Overlap with another live mission of the same employee. Morning and afternoon half-day missions of one date can coexist.</summary>
    public bool Overlaps(MissionRequest o)
    {
        if (!(o.Id != Id && o.EmployeeId == EmployeeId && o.Status is RequestStatus.Pending or RequestStatus.Approved && o.StartDate <= EndDate && StartDate <= o.EndDate)) return false;
        var bothPartial = PartOfDay != null && o.PartOfDay != null && StartDate.Date == o.StartDate.Date;
        return !(bothPartial && PartOfDay != o.PartOfDay);
    }

    /// <summary>Overlap with approved or pending leave of the same employee (a part-day leave plus a part-day mission of the other half is allowed).</summary>
    public bool OverlapsLeave(LeaveRequest l)
    {
        if (!(l.EmployeeId == EmployeeId && l.Status is RequestStatus.Pending or RequestStatus.Approved && l.StartDate <= EndDate && StartDate <= l.EndDate)) return false;
        return !(PartOfDay != null && l.Days < 1 && l.StartDate.Date == l.EndDate.Date && StartDate.Date == l.StartDate.Date && l.PartOfDay != null && l.PartOfDay != PartOfDay);
    }

    public bool Covers(DateTime day) => Status == RequestStatus.Approved && StartDate.Date <= day.Date && EndDate.Date >= day.Date;

    public void CancelApproved(string? reason, DateTime now)
    {
        if (Status != RequestStatus.Approved) throw new DomainException("err.notPending");
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainException("err.reasonRequired");
        Status = RequestStatus.Cancelled; CancelReason = reason.Trim(); DecidedAt = now;
    }
}
