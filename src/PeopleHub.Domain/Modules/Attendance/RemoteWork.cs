namespace PeopleHub.Domain.Entities;

/// <summary>US-RW-001: per-company remote work policy (العمل عن بعد), read from AppSetting "Remote.*". Off by default.</summary>
public enum RemoteProofMode { None = 0, IpAllowlist = 1, Gps = 2 }

public record RemoteWorkRules(bool Enabled = false, int MaxDaysPerMonth = 4, string EmploymentTypes = "FullTime,PartTime,Contractor",
    bool ApprovalNeeded = true, int NoticeDays = 1, bool AllowSameDay = false, bool RequireCheckInOut = true, bool OvertimeOnRemote = true,
    RemoteProofMode ProofMode = RemoteProofMode.None, string AllowedIps = "", double? GpsLat = null, double? GpsLon = null,
    int GpsRadiusM = 500, bool KeepRawLocation = false, int LocationRetentionDays = 30)
{
    public bool Allows(EmploymentType t) => EmploymentTypes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Contains(t.ToString());
}

/// <summary>US-RW-003: a remote work request. A range or a weekly pattern (decision 4) expanded to dated <see cref="RemoteWorkDay"/> rows,
/// each cancellable. Approval cycle manager then HR (kind "Remote"). Remote days are payroll-neutral (US-RW-007): no deduction, no allowance.</summary>
public class RemoteWorkRequest : Approvable
{
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    /// <summary>Comma-separated DayOfWeek numbers for a weekly pattern (e.g. "0,2" for Sun+Tue); null = every working day in the range.</summary>
    public string? WeekDays { get; set; }
    public string Reason { get; set; } = "";
    /// <summary>Number of expanded working days (cached at request time).</summary>
    public int Days { get; set; }
    public bool Retroactive { get; set; }
    public string? EnteredBy { get; set; }
    public string? CancelReason { get; set; }
    public List<RemoteWorkDay> ExpandedDays { get; set; } = [];

    /// <summary>Expands the range or weekly pattern to concrete dates, skipping weekends and holidays.</summary>
    public static List<DateTime> Expand(DateTime start, DateTime end, string? weekDays, IEnumerable<DateTime>? holidays)
    {
        var h = new HashSet<DateTime>((holidays ?? []).Select(x => x.Date));
        HashSet<int>? wd = null;
        if (!string.IsNullOrWhiteSpace(weekDays))
        {
            wd = [];
            foreach (var p in weekDays.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!int.TryParse(p, out var d) || d < 0 || d > 6) throw new DomainException("err.remotePattern");
                wd.Add(d);
            }
            if (wd.Count == 0) throw new DomainException("err.remotePattern");
        }
        var dates = new List<DateTime>();
        for (var d = start.Date; d <= end.Date; d = d.AddDays(1))
            if (!AttendanceCalculator.IsWeekend(d) && !h.Contains(d) && (wd == null || wd.Contains((int)d.DayOfWeek))) dates.Add(d);
        return dates;
    }

    public static RemoteWorkRequest Create(Employee e, DateTime start, DateTime end, string? weekDays, string? reason,
        DateTime today, IEnumerable<DateTime>? holidays, RemoteWorkRules? rules = null, bool retroactive = false, string? enteredBy = null)
    {
        rules ??= new RemoteWorkRules();
        if (!rules.Enabled) throw new DomainException("err.remoteOff");
        if (!e.IsWorking) throw new DomainException("err.terminated");
        if (!rules.Allows(e.EmploymentType)) throw new DomainException("err.remoteType");
        if (reason?.Length > 2000) throw new DomainException("err.required");
        if (end.Date < start.Date) throw new DomainException("err.dates");
        if (start.Date < e.HireDate.Date) throw new DomainException("err.beforeHire");
        if (!retroactive)
        {
            // Same-day allowed lifts the notice floor entirely; otherwise the first day must be at least NoticeDays ahead (never today).
            var earliest = rules.AllowSameDay ? today.Date : today.Date.AddDays(Math.Max(rules.NoticeDays, 1));
            if (start.Date < earliest) throw new DomainException("err.remoteNotice");
        }
        var dates = Expand(start, end, weekDays, holidays);
        if (dates.Count == 0) throw new DomainException("err.noWorkingDays");
        var req = new RemoteWorkRequest { EmployeeId = e.Id, StartDate = start.Date, EndDate = end.Date, WeekDays = string.IsNullOrWhiteSpace(weekDays) ? null : weekDays.Trim(),
            Reason = reason?.Trim() ?? "", Days = dates.Count, Retroactive = retroactive, EnteredBy = enteredBy, Route = BuildRoute(e, ApprovalStage.HR) };
        req.ExpandedDays = dates.Select(d => new RemoteWorkDay { Request = req, Date = d }).ToList();
        return req;
    }

    /// <summary>Dates this live request reserves (pending or approved, not cancelled).</summary>
    public IEnumerable<DateTime> ReservedDates() => Status is RequestStatus.Pending or RequestStatus.Approved
        ? ExpandedDays.Where(d => !d.Cancelled).Select(d => d.Date.Date) : [];

    /// <summary>US-RW-003: the employee cancels one expanded day before it starts.</summary>
    public void CancelDay(int dayId, DateTime today)
    {
        var day = ExpandedDays.FirstOrDefault(d => d.Id == dayId) ?? throw new DomainException("err.notFound");
        if (day.Cancelled) throw new DomainException("err.remoteDayCancelled");
        if (day.Date.Date <= today.Date) throw new DomainException("err.remoteDayPast");
        day.Cancelled = true;
    }

    public void CancelApproved(string? reason, DateTime now)
    {
        if (Status != RequestStatus.Approved) throw new DomainException("err.notPending");
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainException("err.reasonRequired");
        Status = RequestStatus.Cancelled; CancelReason = reason.Trim(); DecidedAt = now;
        foreach (var d in ExpandedDays) d.Cancelled = true;
    }
}

/// <summary>One concrete remote day from a request's expansion; individually cancellable (decision 4).</summary>
public class RemoteWorkDay
{
    public int Id { get; set; }
    public int RequestId { get; set; }
    public RemoteWorkRequest? Request { get; set; }
    public DateTime Date { get; set; }
    public bool Cancelled { get; set; }
}

/// <summary>US-RW-002: per-employee eligibility override by HR (e.g. a fully remote role) with a mandatory reason; overrides the monthly cap.</summary>
public class RemoteWorkEligibility
{
    public int Id { get; set; }
    public int EmployeeId { get; set; }
    public Employee? Employee { get; set; }
    public int MaxDaysPerMonth { get; set; }
    public string Reason { get; set; } = "";
    public string GrantedBy { get; set; } = "";
    public DateTime GrantedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? RevokedBy { get; set; }
    public string? RevokeReason { get; set; }
    public bool Active => RevokedAt == null;
}

/// <summary>US-RW-008a: compares a client IP against a comma/space separated allowlist of plain IPs and CIDR ranges (v4/v6).
/// Returns null when nothing is configured (Not checked); the raw IP is never stored here.</summary>
public static class IpAllowlist
{
    public static bool? Matches(string? ip, string? allowlist)
    {
        var entries = (allowlist ?? "").Split(new[] { ',', ' ', '\n', '\r', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (entries.Length == 0) return null;
        if (!System.Net.IPAddress.TryParse(ip ?? "", out var addr)) return false;
        foreach (var e in entries)
        {
            var parts = e.Split('/');
            if (!System.Net.IPAddress.TryParse(parts[0], out var net)) continue;
            if (net.AddressFamily != addr.AddressFamily) continue;
            var bits = net.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 32 : 128;
            if (parts.Length > 2 || (parts.Length == 2 && (!int.TryParse(parts[1], out var p) || p < 0 || p > bits))) continue;
            var prefix = parts.Length == 2 ? int.Parse(parts[1]) : bits;
            var a = addr.GetAddressBytes(); var n = net.GetAddressBytes();
            var ok = true;
            for (var i = 0; i < prefix / 8 && ok; i++) ok = a[i] == n[i];
            if (ok && prefix % 8 != 0)
            {
                var mask = (byte)(0xFF << (8 - prefix % 8));
                ok = (a[prefix / 8] & mask) == (n[prefix / 8] & mask);
            }
            if (ok) return true;
        }
        return false;
    }
}

/// <summary>US-RW-008b: haversine distance and the coarse band the record keeps instead of raw coordinates.</summary>
public static class GpsMath
{
    public static double DistanceM(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371000;
        double Rad(double d) => d * Math.PI / 180;
        var dLat = Rad(lat2 - lat1); var dLon = Rad(lon2 - lon1);
        var h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * R * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }

    public static int BandM(double distanceM) => distanceM <= 100 ? 100 : distanceM <= 250 ? 250 : distanceM <= 500 ? 500 : distanceM <= 1000 ? 1000 : 25000;
}

/// <summary>US-RW-008b: an employee's explicit GPS consent (opt-in, revocable). No consent, no read.</summary>
public class RemoteGpsConsent
{
    public int Id { get; set; }
    public int EmployeeId { get; set; }
    public Employee? Employee { get; set; }
    public DateTime ConsentedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public bool Active => RevokedAt == null;
}
