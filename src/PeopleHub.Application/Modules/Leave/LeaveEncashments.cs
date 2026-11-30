using System.Globalization;
using PeopleHub.Domain.Entities;
using PeopleHub.Domain.Interfaces;
using PeopleHub.Application.Common;
namespace PeopleHub.Application.Modules.Leave;
/// <summary>US-PH2-004 leave encashment as a days-only approval record. Off per leave type until a maximum is set (setting Leave.Encash.MaxDays.CODE, days per year, default 0 = not allowed). Approval deducts the days from the balance with a ledger entry. It computes no money and changes no payroll: the payout rate and payroll linkage need the owner and a payroll specialist. Illustrative, not legally validated.</summary>
public class LeaveEncashments(IRepository repo, ICurrentUser me, AuditService audit, AppClock clock)
{
 private void Guard() { if (!me.Can(Perm.LeaveAdmin)) throw new DomainException("err.forbidden"); }
 private static string Key(string code) => "Leave.Encash.MaxDays." + code;
 public const string BasisKey = "Leave.Encash.Basis", BasisBoth = "InServiceAndEndOfService", BasisEosOnly = "EndOfServiceOnly";
 /// <summary>Main decision 2026-11-30: default is permissive (today's in-service days-only flow keeps working). EndOfServiceOnly is the approved default of 2026-11-25 and is selectable. Illustrative, not legally validated.</summary>
 public async Task<string> BasisAsync() { var v = (await repo.FirstOrDefaultAsync(repo.Query<AppSetting>().Where(x => x.Key == BasisKey)))?.Value; return v == BasisEosOnly ? BasisEosOnly : BasisBoth; }
 public Task SetBasisAsync(string basis) => repo.AtomicAsync(async () =>
 {
  if (!me.Can(Perm.AdmSettings)) throw new DomainException("err.forbidden");
  if (basis != BasisBoth && basis != BasisEosOnly) throw new DomainException("err.required");
  var row = await repo.FirstOrDefaultAsync(repo.Query<AppSetting>().Where(x => x.Key == BasisKey));
  if (row == null) { row = new() { Key = BasisKey }; repo.Add(row); }
  row.Value = basis;
  audit.Log("LeaveEncashBasis", "Setting", BasisKey, basis == BasisEosOnly ? "End of service only: requests for employees who are still working are refused. Illustrative, not legally validated" : "In service and end of service (default): no change to the days-only in-service flow");
  await repo.SaveAsync();
 });
 public async Task<decimal> MaxDaysAsync(string code)
 {
  Guard();
  var v = (await repo.FirstOrDefaultAsync(repo.Query<AppSetting>().Where(x => x.Key == Key(code))))?.Value;
  return decimal.TryParse(v, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) && d is >= 0 and <= 366 ? d : 0m;
 }
 public Task SetMaxDaysAsync(int leaveTypeId, decimal days) => repo.AtomicAsync(async () =>
 {
  Guard();
  if (days is < 0 or > 366 || decimal.Round(days, 1) != days) throw new DomainException("err.required");
  var t = await repo.FirstOrDefaultAsync(repo.Query<LeaveType>().Where(x => x.Id == leaveTypeId)) ?? throw new DomainException("err.notFound");
  var key = Key(t.Code);
  var row = await repo.FirstOrDefaultAsync(repo.Query<AppSetting>().Where(x => x.Key == key));
  if (row == null) { row = new() { Key = key }; repo.Add(row); }
  row.Value = days.ToString(CultureInfo.InvariantCulture);
  audit.Log("LeaveEncashMax", "LeaveType", t.Code, $"{days} days per year ({(days == 0 ? "not allowed" : "allowed")}); days only, no payout amount; illustrative, not legally validated");
  await repo.SaveAsync();
 });
 /// <summary>US-PH2-016 self-service: the employee sees their own encashment requests (days and status, decision note included); LeaveAdmin sees anyone's. Anyone else gets nothing.</summary>
 public async Task<List<LeaveEncashment>> ForEmployeeAsync(int employeeId)
 {
  if (me.EmployeeId != employeeId && !me.Can(Perm.LeaveAdmin)) return [];
  return await repo.ToListAsync(repo.Query<LeaveEncashment>().Where(x => x.EmployeeId == employeeId).OrderByDescending(x => x.Id));
 }
 public async Task<List<LeaveEncashment>> ListAsync() { Guard(); return await repo.ToListAsync(repo.Query<LeaveEncashment>().OrderByDescending(x => x.Id)); }
 public Task RequestAsync(int employeeId, int leaveTypeId, int year, decimal days) => repo.AtomicAsync(async () =>
 {
  Guard();
  if (days <= 0 || days > 366 || decimal.Round(days, 1) != days || year is < 2000 or > 2100) throw new DomainException("err.required");
  var t = await repo.FirstOrDefaultAsync(repo.Query<LeaveType>().Where(x => x.Id == leaveTypeId)) ?? throw new DomainException("err.notFound");
  var emp = await repo.FirstOrDefaultAsync(repo.Query<Employee>().Where(x => x.Id == employeeId)) ?? throw new DomainException("err.notFound");
  if (emp.IsWorking && await BasisAsync() == BasisEosOnly) throw new DomainException("err.forbidden");
  var max = await MaxDaysAsync(t.Code);
  var open = (await repo.ToListAsync(repo.Query<LeaveEncashment>().Where(x => x.EmployeeId == employeeId && x.LeaveTypeId == leaveTypeId && x.Year == year))).Where(x => x.Status is "Requested" or "HrApproved" or "Approved").Sum(x => x.Days);
  if (max <= 0 || open + days > max) throw new DomainException("err.forbidden");
  var bal = await repo.FirstOrDefaultAsync(repo.Query<LeaveBalance>().Where(x => x.EmployeeId == employeeId && x.LeaveTypeId == leaveTypeId && x.Year == year)) ?? throw new DomainException("err.notFound");
  var pending = (await repo.ToListAsync(repo.Query<LeaveEncashment>().Where(x => x.EmployeeId == employeeId && x.LeaveTypeId == leaveTypeId && x.Year == year && (x.Status == "Requested" || x.Status == "HrApproved")))).Sum(x => x.Days);
  if (days + pending > bal.Remaining) throw new DomainException("err.forbidden");
  repo.Add(new LeaveEncashment { EmployeeId = employeeId, LeaveTypeId = leaveTypeId, Year = year, Days = days, RequestedBy = me.Email, RequestedAt = clock.UtcNow });
  audit.Log("LeaveEncashRequested", "Employee", employeeId, $"{days} days of {t.Code} {year}");
  await repo.SaveAsync();
 });
 public Task DecideAsync(int id, bool approve, string note) => repo.AtomicAsync(async () =>
 {
  Guard();
  if (string.IsNullOrWhiteSpace(note) || note.Trim().Length > 500) throw new DomainException("err.reasonRequired");
  var r = await repo.FirstOrDefaultAsync(repo.Query<LeaveEncashment>().Where(x => x.Id == id)) ?? throw new DomainException("err.notFound");
  if (r.Status != "Requested" && r.Status != "HrApproved") throw new DomainException("err.notPending");
  if (string.Equals(r.RequestedBy, me.Email, StringComparison.OrdinalIgnoreCase)) throw new DomainException("err.forbidden");
  var worker = await repo.FirstOrDefaultAsync(repo.Query<Employee>().Where(x => x.Id == r.EmployeeId)) ?? throw new DomainException("err.notFound");
  // PH2-004b: an end-of-service request needs HR first, then a different person with Finance access. In-service stays single step.
  if (approve && !worker.IsWorking)
  {
   if (r.Status == "Requested")
   {
    r.Status = "HrApproved"; r.DecidedBy = me.Email; r.DecidedAt = clock.UtcNow; r.DecisionNote = "HR: " + note.Trim();
    audit.Log("LeaveEncashHrApproved", "Employee", r.EmployeeId, $"{r.Days} days; waiting for Finance");
    await repo.SaveAsync(); return;
   }
   if (!me.Can(Perm.PayFinance) || string.Equals(r.DecidedBy, me.Email, StringComparison.OrdinalIgnoreCase)) throw new DomainException("err.forbidden");
   note = r.DecisionNote + " | Finance: " + note.Trim();
   if (note.Length > 500) note = note[..500];
  }
  else if (approve && r.Status == "HrApproved") throw new DomainException("err.forbidden");
  if (approve)
  {
   var bal = await repo.FirstOrDefaultAsync(repo.Query<LeaveBalance>().Where(x => x.EmployeeId == r.EmployeeId && x.LeaveTypeId == r.LeaveTypeId && x.Year == r.Year)) ?? throw new DomainException("err.notFound");
   if (r.Days > bal.Remaining) throw new DomainException("err.forbidden");
   bal.Used += r.Days;
   repo.Add(new LeaveTransaction { EmployeeId = r.EmployeeId, LeaveTypeId = r.LeaveTypeId, Year = r.Year, Delta = -r.Days, Kind = "Encashed", Reason = "Encashment approved (days only, no amount)", Actor = me.Email, At = clock.UtcNow });
  }
  r.Status = approve ? "Approved" : "Rejected"; r.DecidedBy = me.Email; r.DecidedAt = clock.UtcNow; r.DecisionNote = note.Trim();
  audit.Log(approve ? "LeaveEncashApproved" : "LeaveEncashRejected", "Employee", r.EmployeeId, $"{r.Days} days; no payout amount computed, payroll not changed");
  await repo.SaveAsync();
 });
 public Task CancelAsync(int id) => repo.AtomicAsync(async () =>
 {
  Guard();
  var r = await repo.FirstOrDefaultAsync(repo.Query<LeaveEncashment>().Where(x => x.Id == id)) ?? throw new DomainException("err.notFound");
  if (r.Status != "Requested" && r.Status != "HrApproved") throw new DomainException("err.notPending");
  r.Status = "Cancelled"; r.DecidedBy = me.Email; r.DecidedAt = clock.UtcNow; r.DecisionNote = "Cancelled";
  audit.Log("LeaveEncashCancelled", "Employee", r.EmployeeId, $"{r.Days} days");
  await repo.SaveAsync();
 });
}
