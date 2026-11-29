using PeopleHub.Domain.Entities;
using PeopleHub.Domain.Interfaces;
using PeopleHub.Application.Common;
namespace PeopleHub.Application.Common;
public static class ShiftCalendar
{
 // US-PH2-005 category grace: optional per employment type override of the shift grace minutes (blank = use the shift value).
 // Stored as AppSetting "Attendance.Grace.<EmploymentType>". Default: no override. Illustrative, not legally validated.
 public static async Task<Dictionary<EmploymentType,int>> GracesAsync(IRepository repo)
 {
  var rows=await repo.ToListAsync(repo.Query<AppSetting>().Where(x=>x.Key.StartsWith("Attendance.Grace.")));var map=new Dictionary<EmploymentType,int>();
  foreach(var t in Enum.GetValues<EmploymentType>())if(int.TryParse(rows.FirstOrDefault(x=>x.Key=="Attendance.Grace."+t)?.Value,out var g)&&g>=0&&g<=240)map[t]=g;return map;
 }
 // US-PH2-005 rounding and overtime eligibility, same storage style: AppSetting "Attendance.RoundLate|RoundOvertime|OvertimeThreshold|OvertimeEligible.<EmploymentType>". Defaults: off / eligible.
 public static readonly string[] RuleFields=["RoundLate","RoundOvertime","OvertimeThreshold","OvertimeEligible"];
 public static async Task<AttendanceRules> RulesAsync(IRepository repo,EmploymentType t)
 {
  var rows=await repo.ToListAsync(repo.Query<AppSetting>().Where(x=>x.Key.StartsWith("Attendance.")&&x.Key.EndsWith("."+t)));
  string? V(string f)=>rows.FirstOrDefault(x=>x.Key=="Attendance."+f+"."+t)?.Value;
  int? I(string f,int max)=>int.TryParse(V(f),out var n)&&n>=0&&n<=max?n:null;
  return new AttendanceRules(await GraceAsync(repo,t),I("RoundLate",60)??0,I("RoundOvertime",60)??0,V("OvertimeEligible")!="false",I("OvertimeThreshold",240));
 }
 public static async Task SetRuleAsync(IRepository repo,ICurrentUser me,AuditService audit,EmploymentType t,string field,string? value)
 {
  if(!me.Can(Perm.OrgManage))throw new DomainException("err.forbidden");if(!RuleFields.Contains(field))throw new DomainException("err.required");
  value=string.IsNullOrWhiteSpace(value)?"":value.Trim();
  if(field=="OvertimeEligible"){if(value is not("" or "true" or "false"))throw new DomainException("err.required");}
  else if(value!=""&&!(int.TryParse(value,out var n)&&n>=0&&n<=(field=="OvertimeThreshold"?240:60)))throw new DomainException("err.required");
  var key="Attendance."+field+"."+t;var v=await repo.FirstOrDefaultAsync(repo.Query<AppSetting>().Where(x=>x.Key==key));if(v==null){v=new(){Key=key};repo.Add(v);}
  v.Value=value;audit.Log("AttendanceRule","EmploymentType",t.ToString(),$"{field} = {(value==""?"default":value)} for {t} (illustrative policy, not legally validated)");await repo.SaveAsync();
 }
 public static async Task<int?> GraceAsync(IRepository repo,EmploymentType t){var m=await GracesAsync(repo);return m.TryGetValue(t,out var g)?g:null;}
 public static async Task SetGraceAsync(IRepository repo,ICurrentUser me,AuditService audit,EmploymentType t,int? minutes)
 {
  if(!me.Can(Perm.OrgManage))throw new DomainException("err.forbidden");if(minutes is<0 or>240)throw new DomainException("err.required");
  var key="Attendance.Grace."+t;var v=await repo.FirstOrDefaultAsync(repo.Query<AppSetting>().Where(x=>x.Key==key));if(v==null){v=new(){Key=key};repo.Add(v);}
  v.Value=minutes?.ToString(System.Globalization.CultureInfo.InvariantCulture)??"";audit.Log("AttendanceGrace","EmploymentType",t.ToString(),minutes==null?"Cleared; the shift grace applies":$"{minutes} minutes grace overrides the shift value for this employment type (default none; illustrative, owner can change)");await repo.SaveAsync();
 }
 public static int? ShiftId(Employee e,DateTime day,IEnumerable<EmployeeAssignment> history,IEnumerable<EmployeeShiftDay> overrides)
 {
  var one=overrides.FirstOrDefault(x=>x.EmployeeId==e.Id&&x.Date.Date==day.Date);if(one!=null)return one.ShiftId;
  var a=history.Where(x=>x.EmployeeId==e.Id&&x.EffectiveFrom<=day.Date&&(x.EffectiveTo==null||day.Date<x.EffectiveTo)).OrderByDescending(x=>x.EffectiveFrom).ThenByDescending(x=>x.Id).FirstOrDefault();return a?.ShiftId??e.ShiftId;
 }
 public static DateTime WorkDate(DateTime time,Shift shift)=>shift.IsNight && time.TimeOfDay<=shift.End?time.Date.AddDays(-1):time.Date;
 public static DateTime? OvernightOut(DateTime date,DateTime? checkIn,DateTime? checkOut,Shift shift)=>shift.IsNight&&checkIn!=null&&checkOut!=null&&checkOut<=checkIn?checkOut.Value.AddDays(1):checkOut;
}
public class ShiftSchedule(IRepository repo,ICurrentUser me,AppClock clock,AuditService audit)
{
 public async Task<List<EmployeeShiftDay>> ListAsync(int employeeId,AccessScope scope){if(!await scope.CanSeeAsync(employeeId))throw new DomainException("err.forbidden");return await repo.ToListAsync(repo.Query<EmployeeShiftDay>().Where(x=>x.EmployeeId==employeeId).OrderByDescending(x=>x.Date).Take(90));}
 public Task SetAsync(int employeeId,DateTime date,int shiftId,string reason)=>repo.AtomicAsync(async()=>
 {
  if(!me.Can(Perm.AttManage))throw new DomainException("err.forbidden");if(date<clock.Today||date.Year>9998||string.IsNullOrWhiteSpace(reason))throw new DomainException("err.required");var e=await repo.FirstOrDefaultAsync(repo.Query<Employee>().Where(e=>e.Id==employeeId))??throw new DomainException("err.notFound");if(!await repo.AnyAsync(repo.Query<Shift>().Where(s=>s.Id==shiftId)))throw new DomainException("err.notFound");
  var row=await repo.FirstOrDefaultAsync(repo.Query<EmployeeShiftDay>().Where(x=>x.EmployeeId==employeeId&&x.Date==date.Date));if(row==null){row=new(){EmployeeId=employeeId,Date=date.Date};repo.Add(row);}row.ShiftId=shiftId;row.Actor=me.Email;row.At=clock.UtcNow;row.Reason=reason.Trim();e.LeaveRequestStamp=Guid.NewGuid().ToString("N");audit.Log("ScheduleShift","Employee",employeeId,$"{date:yyyy-MM-dd}, shift #{shiftId}: {reason.Trim()}");await repo.SaveAsync();
 });
 public Task RotateAsync(int employeeId,DateTime from,DateTime to,string pattern,string reason)=>repo.AtomicAsync(async()=>
 {
  if(!me.Can(Perm.AttManage))throw new DomainException("err.forbidden");
  from=from.Date;to=to.Date;
  if(from<clock.Today||to<from||to.Year>9998||(to-from).TotalDays>92||string.IsNullOrWhiteSpace(reason))throw new DomainException("err.required");
  var tokens=(pattern??"").Split(',',StringSplitOptions.TrimEntries);var sequence=new List<int>();
  foreach(var token in tokens){if(!int.TryParse(token,out var id)||id<=0)throw new DomainException("err.required");sequence.Add(id);}
  if(sequence.Count<1||sequence.Count>31)throw new DomainException("err.required");
  var valid=await repo.ToListAsync(repo.Query<Shift>());if(sequence.Any(id=>valid.All(s=>s.Id!=id)))throw new DomainException("err.notFound");
  var employee=await repo.FirstOrDefaultAsync(repo.Query<Employee>().Where(e=>e.Id==employeeId))??throw new DomainException("err.notFound");
  if(await repo.AnyAsync(repo.Query<EmployeeShiftDay>().Where(x=>x.EmployeeId==employeeId&&x.Date>=from&&x.Date<=to)))throw new DomainException("err.overlap");
  for(var day=from;day<=to;day=day.AddDays(1))repo.Add(new EmployeeShiftDay{EmployeeId=employeeId,Date=day,ShiftId=sequence[(day-from).Days%sequence.Count],Reason=reason.Trim(),Actor=me.Email,At=clock.UtcNow});
  employee.LeaveRequestStamp=Guid.NewGuid().ToString("N");audit.Log("RotateShifts","Employee",employeeId,$"{from:yyyy-MM-dd} to {to:yyyy-MM-dd}, calendar-day pattern {string.Join(',',sequence)}: {reason.Trim()}");await repo.SaveAsync();
 });
 public Task<Dictionary<EmploymentType,int>> GracesAsync()=>ShiftCalendar.GracesAsync(repo);
 public Task<AttendanceRules> RulesAsync(EmploymentType type)=>ShiftCalendar.RulesAsync(repo,type);
 public Task SetRuleAsync(EmploymentType type,string field,string? value)=>ShiftCalendar.SetRuleAsync(repo,me,audit,type,field,value);
 public Task SetGraceAsync(EmploymentType type,int? minutes)=>ShiftCalendar.SetGraceAsync(repo,me,audit,type,minutes);
 public Task AddShiftAsync(string name,string? nameAr,TimeSpan start,TimeSpan end,int grace,int maxLate,bool flexible=false,TimeSpan? latestStart=null,int? requiredMinutes=null)=>repo.AtomicAsync(async()=>
 {
  if(!me.Can(Perm.OrgManage))throw new DomainException("err.forbidden");if(string.IsNullOrWhiteSpace(name)||name.Length>100||start<TimeSpan.Zero||start>=TimeSpan.FromDays(1)||end<TimeSpan.Zero||end>=TimeSpan.FromDays(1)||start==end||grace<0||maxLate<grace||maxLate>1440)throw new DomainException("err.required");if(flexible&&(latestStart==null||requiredMinutes is not >0||requiredMinutes>1440||latestStart<start||latestStart>=TimeSpan.FromDays(1)||latestStart.Value.TotalMinutes+requiredMinutes>1440||end.TotalMinutes!=latestStart.Value.TotalMinutes+requiredMinutes||end<=start))throw new DomainException("err.required");repo.Add(new Shift{Flexible=flexible,LatestStart=flexible?latestStart:null,RequiredMinutes=flexible?requiredMinutes:null,Name=name.Trim(),NameAr=nameAr?.Trim()??"",Start=start,End=end,GraceMinutes=grace,MaxLateMinutes=maxLate});audit.Log("Create","Shift",name.Trim(),$"{start}-{end}, grace {grace}");await repo.SaveAsync();
 });
}
