using System.Text;
using PeopleHub.Domain.Entities;
using PeopleHub.Domain.Interfaces;
using PeopleHub.Application.Common;
namespace PeopleHub.Application.Modules.Leave;
/// <summary>NEW-05 year-rollover run for the current company: a preview of what opening balances would be created for a year (carry-forward capped at the leave type maximum, the excess forfeited), a run that creates them through the existing ledgered balance path, and a CSV report. Idempotent: a balance that already exists is never touched, so a second run changes nothing. Illustrative, not legally validated.</summary>
public class LeaveRollover(IRepository repo, ICurrentUser me, LeaveService leave, AuditService audit)
{
 public record Row(int EmployeeId, string Employee, string Type, decimal PreviousRemaining, decimal CarriedOver, decimal Forfeited);
 private void Guard() { if (!me.Can(Perm.LeaveAdmin)) throw new DomainException("err.forbidden"); }
 public async Task<List<Row>> PreviewAsync(int year)
 {
  Guard();
  if (year is < 2001 or > 2100) throw new DomainException("err.required");
  var types = (await leave.TypesAsync()).Where(t => t.DeductsBalance).ToList();
  var emps = await repo.ToListAsync(repo.Query<Employee>().Where(e => e.Status == EmployeeStatus.Active || e.Status == EmployeeStatus.OnLeave));
  var prev = await repo.ToListAsync(repo.Query<LeaveBalance>().Where(b => b.Year == year - 1));
  var cur = await repo.ToListAsync(repo.Query<LeaveBalance>().Where(b => b.Year == year));
  var rows = new List<Row>();
  foreach (var e in emps.OrderBy(x => x.Id))
   foreach (var t in types)
   {
    if (cur.Any(b => b.EmployeeId == e.Id && b.LeaveTypeId == t.Id)) continue;
    var p = prev.FirstOrDefault(b => b.EmployeeId == e.Id && b.LeaveTypeId == t.Id);
    if (p == null) continue;
    var rem = Math.Max(0, p.Remaining); var carried = Math.Min(rem, t.MaxCarryOver);
    rows.Add(new Row(e.Id, e.FullName, t.Code, p.Remaining, carried, rem - carried));
   }
  return rows;
 }
 public async Task<List<Row>> RunAsync(int year)
 {
  var rows = await PreviewAsync(year);
  foreach (var id in rows.Select(r => r.EmployeeId).Distinct()) await leave.BalancesAsync(id, year);
  audit.Log("LeaveRolloverRun", "Company", year, $"{rows.Count} opening balances created for {year}, {rows.Sum(r => r.CarriedOver)} days carried, {rows.Sum(r => r.Forfeited)} days forfeited; illustrative, not legally validated");
  await repo.SaveAsync();
  return rows;
 }
 public static string Csv(IEnumerable<Row> rows)
 {
  var sb = new StringBuilder("EmployeeId,Employee,LeaveType,PreviousRemaining,CarriedOver,Forfeited\n");
  foreach (var r in rows) sb.Append(r.EmployeeId).Append(',').Append('"').Append(r.Employee.Replace("\"", "\"\"")).Append("\",").Append(r.Type).Append(',').Append(r.PreviousRemaining).Append(',').Append(r.CarriedOver).Append(',').Append(r.Forfeited).Append('\n');
  return sb.ToString();
 }
}
