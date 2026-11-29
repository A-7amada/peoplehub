using PeopleHub.Application.Modules.Leave;
using Microsoft.EntityFrameworkCore;
using PeopleHub.Application.Common;
using PeopleHub.Infrastructure.Persistence;
using PeopleHub.Domain.Entities;
namespace PeopleHub.Tests;
/// <summary>US-PH2-003: expiry warning, balance breakdown, controlled retroactive recalculation. Illustrative defaults, not legally validated.</summary>
public class LeaveBalanceToolsTests
{
 class U(int? emp,params string[] g):ICurrentUser{public string Email=>"hr@example.local";public int? EmployeeId=>emp;public int UserId=>1;public bool IsAuthenticated=>true;public bool IsInRole(string r)=>false;public bool Can(string p)=>g.Contains(p);}
 [Fact]public void ExpiryDateAndAtRiskFollowThePolicy()
 {
  var p=new LeavePolicy{Enabled=true,CarryExpiryMonths=3};
  Assert.Equal(new DateTime(2026,4,1),LeaveBalanceTools.ExpiryDate(p,2026));
  Assert.Null(LeaveBalanceTools.ExpiryDate(new LeavePolicy{Enabled=true,CarryExpiryMonths=0},2026));
  Assert.Null(LeaveBalanceTools.ExpiryDate(new LeavePolicy{Enabled=false,CarryExpiryMonths=3},2026));
  Assert.Null(LeaveBalanceTools.ExpiryDate(null,2026));
  Assert.Equal(4m,LeaveBalanceTools.AtRisk(5,1));Assert.Equal(0m,LeaveBalanceTools.AtRisk(5,9));Assert.Equal(0m,LeaveBalanceTools.AtRisk(0,0));
 }
 static async Task<(AppDbContext d,AppClock c,int typeId,Employee e,LeavePolicy pol)> Setup()
 {
  var d=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options);await d.Database.OpenConnectionAsync();await d.Database.MigrateAsync();
  await SeedData.InitializeAsync(d,"Admin123!","Demo123!",new DateTime(2026,11,24));
  var c=new AppClock(TimeProvider.System);var t=await d.Set<LeaveType>().FirstAsync(x=>x.DeductsBalance);
  var e=await d.Set<Employee>().Where(x=>x.HireDate<new DateTime(2025,1,1)).OrderBy(x=>x.Id).FirstAsync();
  var pol=await d.Set<LeavePolicy>().FirstOrDefaultAsync(p=>p.LeaveTypeId==t.Id);
  if(pol==null){pol=new LeavePolicy{LeaveTypeId=t.Id};d.Add(pol);}
  pol.Enabled=true;pol.WaitingMonths=0;pol.Accrual="Annual";pol.ProrateFirstYear=true;pol.CarryExpiryMonths=Math.Min(24,c.Today.Month+1);
  foreach(var x in await d.Set<LeaveEntitlementTier>().Where(x=>x.LeaveTypeId==t.Id).ToListAsync())d.Remove(x);
  d.Add(new LeaveEntitlementTier{LeaveTypeId=t.Id,FromServiceYears=0,Days=21});
  foreach(var b in await d.Set<LeaveBalance>().Where(b=>b.EmployeeId==e.Id&&b.LeaveTypeId==t.Id&&b.Year==c.Today.Year).ToListAsync())d.Remove(b);
  await d.SaveChangesAsync();
  return (d,c,t.Id,e,pol);
 }
 [Fact]public async Task ExpiringListsOnlyUnusedCarriedDaysInsideTheWindow_AndNeedsLeaveAdmin()
 {
  var (d,c,typeId,e,_)=await Setup();var y=c.Today.Year;
  d.Add(new LeaveBalance{EmployeeId=e.Id,LeaveTypeId=typeId,Year=y,Entitled=21,CarriedOver=5,Used=1});await d.SaveChangesAsync();
  var hr=new LeaveBalanceTools(d,new U(null,Perm.LeaveAdmin),new AuditService(d,new U(null,Perm.LeaveAdmin),c),c);
  var rows=await hr.ExpiringAsync(366);
  var r=Assert.Single(rows,x=>x.Employee.Id==e.Id);Assert.Equal(4m,r.AtRisk);Assert.True(r.DaysLeft>=0);
  Assert.DoesNotContain(await hr.ExpiringAsync(1),x=>x.Employee.Id==e.Id&&x.DaysLeft>1);
  await Assert.ThrowsAsync<DomainException>(()=>new LeaveBalanceTools(d,new U(1),new AuditService(d,new U(1),c),c).ExpiringAsync());
  await Assert.ThrowsAsync<DomainException>(()=>hr.ExpiringAsync(0));
 }
 [Fact]public async Task BreakdownShowsOwnBalancesSplitAndRefusesOthers()
 {
  var (d,c,typeId,e,_)=await Setup();var y=c.Today.Year;
  d.Add(new LeaveBalance{EmployeeId=e.Id,LeaveTypeId=typeId,Year=y,Entitled=21,CarriedOver=5,Used=7});await d.SaveChangesAsync();
  var self=new LeaveBalanceTools(d,new U(e.Id),new AuditService(d,new U(e.Id),c),c);
  var row=Assert.Single(await self.BreakdownAsync(e.Id,y),x=>x.Type.Id==typeId);
  Assert.Equal((21m,5m,7m,19m,0m),(row.Entitled,row.Carried,row.Used,row.Remaining,row.CarryAtRisk));Assert.NotNull(row.CarryExpiresOn);
  await Assert.ThrowsAsync<DomainException>(()=>new LeaveBalanceTools(d,new U(e.Id+1000),new AuditService(d,new U(1),c),c).BreakdownAsync(e.Id,y));
 }
 [Fact]public async Task RecalcPreviewChangesNothing_ApplyNeedsReasonAdjustsLedgersAndSkipsBelowUsed()
 {
  var (d,c,typeId,e,_)=await Setup();var y=c.Today.Year;
  var other=await d.Set<Employee>().Where(x=>x.Id!=e.Id&&x.HireDate<new DateTime(2025,1,1)).OrderBy(x=>x.Id).FirstAsync();
  foreach(var b in await d.Set<LeaveBalance>().Where(b=>b.EmployeeId==other.Id&&b.LeaveTypeId==typeId&&b.Year==y).ToListAsync())d.Remove(b);
  d.Add(new LeaveBalance{EmployeeId=e.Id,LeaveTypeId=typeId,Year=y,Entitled=10,CarriedOver=0,Used=2});
  d.Add(new LeaveBalance{EmployeeId=other.Id,LeaveTypeId=typeId,Year=y,Entitled=10,CarriedOver=0,Used=25});await d.SaveChangesAsync();
  var u=new U(null,Perm.LeaveAdmin);var hr=new LeaveBalanceTools(d,u,new AuditService(d,u,c),c);
  var tx0=await d.Set<LeaveTransaction>().CountAsync();
  var (_,prev)=await hr.RecalcAsync(typeId,y,false,null);
  Assert.Equal(21m,prev.Single(r=>r.Employee.Id==e.Id).Target);Assert.True(prev.Single(r=>r.Employee.Id==other.Id).Skipped);
  Assert.Equal(10m,(await d.Set<LeaveBalance>().FirstAsync(b=>b.EmployeeId==e.Id&&b.LeaveTypeId==typeId&&b.Year==y)).Entitled);Assert.Equal(tx0,await d.Set<LeaveTransaction>().CountAsync());
  await Assert.ThrowsAsync<DomainException>(()=>hr.RecalcAsync(typeId,y,true,"  "));
  await Assert.ThrowsAsync<DomainException>(()=>hr.RecalcAsync(typeId,y-5,false,null));
  await Assert.ThrowsAsync<DomainException>(()=>new LeaveBalanceTools(d,new U(1),new AuditService(d,new U(1),c),c).RecalcAsync(typeId,y,false,null));
  await hr.RecalcAsync(typeId,y,true,"policy corrected");
  Assert.Equal(21m,(await d.Set<LeaveBalance>().FirstAsync(b=>b.EmployeeId==e.Id&&b.LeaveTypeId==typeId&&b.Year==y)).Entitled);
  Assert.Equal(10m,(await d.Set<LeaveBalance>().FirstAsync(b=>b.EmployeeId==other.Id&&b.LeaveTypeId==typeId&&b.Year==y)).Entitled); // skipped, not forced
  var t=await d.Set<LeaveTransaction>().Where(x=>x.EmployeeId==e.Id&&x.Kind=="Adjustment"&&x.Reason.Contains("policy corrected")).SingleAsync();Assert.Equal(11m,t.Delta);
  Assert.True(await d.Set<AuditLog>().AnyAsync(a=>a.Action=="Recalculate"));
  var again=await hr.RecalcAsync(typeId,y,true,"repeat");Assert.DoesNotContain(again.Rows,r=>r.Employee.Id==e.Id); // idempotent
 }
}
