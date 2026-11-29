using PeopleHub.Domain.Entities;
using PeopleHub.Domain.Interfaces;
using PeopleHub.Application.Common;
namespace PeopleHub.Application.Modules.Employees;
/// <summary>US-PH2-016: employees change their own phone, address, email and marital status through a review rule. Default rule: HR reviews each change (setting ess.profileReview = Review). Direct mode applies it at once and still records it. National ID, bank details and pay are never changed here.</summary>
public class ProfileChanges(IRepository repo, ICurrentUser me, AuditService audit, AppClock clock)
{
 public const string ModeKey = "ess.profileReview";
 public static readonly string[] Fields = ["Phone", "Address", "Email", "MaritalStatus"];
 public async Task<string> ModeAsync() => (await repo.FirstOrDefaultAsync(repo.Query<AppSetting>().Where(x => x.Key == ModeKey)))?.Value == "Direct" ? "Direct" : "Review";
 public Task SetModeAsync(string mode) => repo.AtomicAsync(async () =>
 {
  if (!me.Can(Perm.AdmSettings) || mode is not ("Review" or "Direct")) throw new DomainException("err.forbidden");
  var row = await repo.FirstOrDefaultAsync(repo.Query<AppSetting>().Where(x => x.Key == ModeKey));
  if (row == null) { row = new() { Key = ModeKey }; repo.Add(row); }
  row.Value = mode; audit.Log("Update", "ProfileReviewRule", mode, "Personal-information change rule: " + mode + " (default Review)"); await repo.SaveAsync();
 });
 static string Clean(string field, string? v)
 {
  v = (v ?? "").Trim();
  if (v.Length == 0 || v.Length > 200 || v.Any(char.IsControl)) throw new DomainException("err.required");
  if (field == "Email" && (!v.Contains('@') || v.Contains(' '))) throw new DomainException("err.required");
  if (field == "Phone" && v.Any(c => !(char.IsDigit(c) || c is '+' or ' ' or '-' or '(' or ')'))) throw new DomainException("err.required");
  return v;
 }
 static string Read(Employee e, string f) => f switch { "Phone" => e.Phone, "Address" => e.Address, "Email" => e.Email, _ => e.MaritalStatus };
 static void Write(Employee e, string f, string v) { switch (f) { case "Phone": e.Phone = v; break; case "Address": e.Address = v; break; case "Email": e.Email = v; break; default: e.MaritalStatus = v; break; } }
 /// <summary>Submitted by the signed-in employee for themselves only.</summary>
 public Task RequestAsync(string field, string newValue) => repo.AtomicAsync(async () =>
 {
  if (me.EmployeeId is not int id || !Fields.Contains(field)) throw new DomainException("err.forbidden");
  var v = Clean(field, newValue); var e = await repo.FirstOrDefaultAsync(repo.Query<Employee>().Where(x => x.Id == id)) ?? throw new DomainException("err.notFound");
  var old = Read(e, field); if (old == v) throw new DomainException("err.required");
  if (await repo.AnyAsync(repo.Query<ProfileChangeRequest>().Where(x => x.EmployeeId == id && x.Field == field && x.Status == "Pending"))) throw new DomainException("err.required");
  var direct = await ModeAsync() == "Direct";
  repo.Add(new ProfileChangeRequest { EmployeeId = id, Field = field, OldValue = old, NewValue = v, Status = direct ? "Applied" : "Pending", RequestedAt = clock.UtcNow, DecidedBy = direct ? "direct mode" : "", DecidedAt = direct ? clock.UtcNow : null });
  if (direct) Write(e, field, v);
  audit.Log(direct ? "ProfileChangeApplied" : "ProfileChangeRequested", "Employee", id, $"{field} (values not logged)"); await repo.SaveAsync();
 });
 public Task DecideAsync(int requestId, bool approve, string note) => repo.AtomicAsync(async () =>
 {
  if (!me.Can(Perm.EmpManage) || (note ?? "").Length > 1000) throw new DomainException("err.forbidden");
  var r = await repo.FirstOrDefaultAsync(repo.Query<ProfileChangeRequest>().Where(x => x.Id == requestId)) ?? throw new DomainException("err.notFound");
  if (r.Status != "Pending") throw new DomainException("err.forbidden");
  if (me.EmployeeId == r.EmployeeId) throw new DomainException("err.forbidden");
  var e = await repo.FirstOrDefaultAsync(repo.Query<Employee>().Where(x => x.Id == r.EmployeeId)) ?? throw new DomainException("err.notFound");
  if (approve) { if (Read(e, r.Field) != r.OldValue) throw new DomainException("err.forbidden"); Write(e, r.Field, r.NewValue); }
  r.Status = approve ? "Approved" : "Rejected"; r.DecidedBy = me.Email; r.DecidedAt = clock.UtcNow; r.Note = (note ?? "").Trim();
  audit.Log(approve ? "ProfileChangeApproved" : "ProfileChangeRejected", "Employee", r.EmployeeId, r.Field); await repo.SaveAsync();
 });
 /// <summary>HR sees all; an employee sees only their own.</summary>
 public async Task<List<ProfileChangeRequest>> ListAsync()
 {
  var all = await repo.ToListAsync(repo.Query<ProfileChangeRequest>().OrderByDescending(x => x.Id).Take(200));
  if (me.Can(Perm.EmpManage)) return all;
  return me.EmployeeId is int id ? all.Where(x => x.EmployeeId == id).ToList() : [];
 }
}
