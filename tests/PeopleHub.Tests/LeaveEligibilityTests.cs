using PeopleHub.Application.Modules.Leave;
using Microsoft.EntityFrameworkCore;
using PeopleHub.Application.Common;
using PeopleHub.Infrastructure.Persistence;
using PeopleHub.Domain.Entities;
namespace PeopleHub.Tests;
/// <summary>US-PH2-001: eligibility by employment type, grade and branch; pause and exit conditions; impact preview. Illustrative defaults, not legally validated.</summary>
public class LeaveEligibilityTests
{
 static List<LeaveEntitlementTier> Tiers()=>[new(){FromServiceYears=0,Days=21}];
 static LeavePolicy P(string accrual="Annual")=>new(){WaitingMonths=0,Accrual=accrual,ProrateFirstYear=true,Enabled=true};
 [Fact]public void EmptyConditionsMeanEveryone_AndConditionsNarrowEligibility()
 {
  Assert.True(LeavePolicyRules.GroupEligible(P(),2,1,9));
  var p=P();p.EligibleEmploymentTypes="0,1";p.MinGrade=3;p.EligibleBranchIds="1,2";
  Assert.True(LeavePolicyRules.GroupEligible(p,0,3,2));
  Assert.False(LeavePolicyRules.GroupEligible(p,2,3,2)); // contractor
  Assert.False(LeavePolicyRules.GroupEligible(p,0,2,2)); // grade too low
  Assert.False(LeavePolicyRules.GroupEligible(p,0,3,5)); // other branch
 }
 [Fact]public void IneligibleEmployeeGetsNothing()
 {
  var r=LeavePolicyRules.Calculate(P(),Tiers(),21,new(2020,1,1),null,new(2026,6,30),new LeavePolicyRules.Who(false));
  Assert.False(r.Eligible);Assert.Equal(0m,r.GrantThisYear);Assert.Equal(0m,r.AccruedToDate);
  Assert.Equal(0,LeavePolicyRules.OpeningDays(P(),Tiers(),21,new(2020,1,1),null,2026,new LeavePolicyRules.Who(false)));
  Assert.Equal(0m,LeavePolicyRules.MonthlyAccrued(P("Monthly"),Tiers(),21,new(2020,1,1),null,new(2026,6,30),new LeavePolicyRules.Who(false)));
 }
 [Fact]public void PauseOnlyAppliesWhenTheFlagIsOn()
 {
  var on=P("Monthly");var onLeave=new LeavePolicyRules.Who(true,null,true);
  Assert.NotNull(LeavePolicyRules.MonthlyAccrued(on,Tiers(),21,new(2020,1,1),null,new(2026,6,30),onLeave)); // default: accrual continues
  on.PauseWhileOnLeave=true;
  Assert.Null(LeavePolicyRules.MonthlyAccrued(on,Tiers(),21,new(2020,1,1),null,new(2026,6,30),onLeave)); // paused: nothing added
  Assert.NotNull(LeavePolicyRules.MonthlyAccrued(on,Tiers(),21,new(2020,1,1),null,new(2026,6,30),new LeavePolicyRules.Who(true,null,false)));
 }
 [Fact]public void ExitDateEndsAccrualAndProratesTheExitYear()
 {
  // left 31 March 2026: 3 full months worked: 21*3/12 = 5.25 -> 5.0 (rounded down to half day)
  var who=new LeavePolicyRules.Who(true,new DateTime(2026,3,31));
  Assert.Equal(5m,LeavePolicyRules.Calculate(P(),Tiers(),21,new(2020,1,1),null,new(2026,12,31),who).GrantThisYear);
  var noProrate=P();noProrate.ProrateOnExit=false;
  Assert.Equal(21m,LeavePolicyRules.Calculate(noProrate,Tiers(),21,new(2020,1,1),null,new(2026,12,31),who).GrantThisYear);
  // monthly accrual stops at the exit date even when measured later
  var mo=LeavePolicyRules.Calculate(P("Monthly"),Tiers(),21,new(2020,1,1),null,new(2026,12,31),who);
  Assert.Equal(5m,mo.AccruedToDate);
  // a later year gets nothing
  Assert.Equal(0m,LeavePolicyRules.Calculate(P(),Tiers(),21,new(2020,1,1),null,new(2027,6,30),who).GrantThisYear);
 }
 class U(params string[] g):ICurrentUser{public string Email=>"admin@example.local";public int? EmployeeId=>1;public int UserId=>1;public bool IsAuthenticated=>true;public bool IsInRole(string r)=>false;public bool Can(string p)=>g.Contains(p);}
 [Fact]public async Task SaveStoresConditionsAuditsOldValuesAndImpactPreviewChangesNothing()
 {
  var d=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options);await d.Database.OpenConnectionAsync();await d.Database.MigrateAsync();
  await SeedData.InitializeAsync(d,"Admin123!","Demo123!",new DateTime(2026,11,24));
  var c=new AppClock(TimeProvider.System);var admin=new U(Perm.AdmSettings);var none=new U();
  var typeId=(await d.Set<LeaveType>().FirstAsync(t=>t.DeductsBalance)).Id;
  var svc=new LeavePolicyService(d,admin,c,new AuditService(d,admin,c));
  await Assert.ThrowsAsync<DomainException>(()=>new LeavePolicyService(d,none,c,new AuditService(d,none,c)).ImpactAsync(typeId,true,0,"Annual",true,"0,,21",null,0,null,true));
  await Assert.ThrowsAsync<DomainException>(()=>svc.SaveAsync(typeId,true,0,"Annual",true,3,true,false,8,"0,,21","9",0,null,false,true)); // employment type 9 does not exist
  await Assert.ThrowsAsync<DomainException>(()=>svc.SaveAsync(typeId,true,0,"Annual",true,3,true,false,8,"0,,21","0,x",0,null,false,true));
  await svc.SaveAsync(typeId,false,6,"Annual",true,3,true,false,8,"0,,21","0,1",2,"1",true,false);await d.SaveChangesAsync();
  var pol=(await svc.ListAsync()).Single(r=>r.Type.Id==typeId).Policy;
  Assert.Equal("0,1",pol.EligibleEmploymentTypes);Assert.Equal(2,pol.MinGrade);Assert.Equal("1",pol.EligibleBranchIds);Assert.True(pol.PauseWhileOnLeave);Assert.False(pol.ProrateOnExit);
  await svc.SaveAsync(typeId,false,6,"Annual",true,3,true,false,8,"0,,21","",0,"",false,true);await d.SaveChangesAsync();
  Assert.Contains(await d.Set<AuditLog>().Where(a=>a.Entity=="LeavePolicy").Select(a=>a.Details).ToListAsync(),x=>x.Contains("was:")&&x.Contains("minGrade=2"));
  var balances=await d.Set<LeaveBalance>().CountAsync();var tx=await d.Set<LeaveTransaction>().CountAsync();
  var (type,rows)=await svc.ImpactAsync(typeId,true,0,"Annual",true,"0,,21","2",0,null,true); // contractors only
  Assert.Equal(typeId,type.Id);Assert.NotEmpty(rows);
  Assert.All(rows,r=>Assert.Equal(r.Employee.EmploymentType==EmploymentType.Contractor,r.Eligible));
  Assert.Equal(balances,await d.Set<LeaveBalance>().CountAsync());Assert.Equal(tx,await d.Set<LeaveTransaction>().CountAsync());
 }
}
/// <summary>US-PH2-002 attendance conflict rule.</summary>
public class LeaveAttendanceConflictTests
{
 static AttendanceRecord R(DateTime d,bool checkedIn=true,int worked=480)=>new(){Date=d,CheckIn=checkedIn?d.AddHours(9):null,WorkedMinutes=worked};
 [Fact]public void WholeDayLeaveOverACheckedInDayConflicts()
 {
  Assert.True(LeaveRequest.ConflictsWithAttendance([R(new(2026,12,1))],new(2026,11,30),new(2026,12,2),1));
  Assert.True(LeaveRequest.ConflictsWithAttendance([R(new(2026,12,1),false,60)],new(2026,12,1),new(2026,12,1),3));
 }
 [Fact]public void NoConflictOutsideTheDatesOrWithEmptyRecordsOrForPartDays()
 {
  Assert.False(LeaveRequest.ConflictsWithAttendance([R(new(2026,12,5))],new(2026,11,30),new(2026,12,2),1));
  Assert.False(LeaveRequest.ConflictsWithAttendance([R(new(2026,12,1),false,0)],new(2026,12,1),new(2026,12,1),1));
  Assert.False(LeaveRequest.ConflictsWithAttendance([R(new(2026,12,1))],new(2026,12,1),new(2026,12,1),0.5m));
 }
}
