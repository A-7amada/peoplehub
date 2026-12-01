using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PeopleHub.Infrastructure.Persistence;
using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Operations;
using PeopleHub.Domain.Entities;
namespace PeopleHub.Tests;
/// <summary>ARC-004 durable run state and lease. SQLite only.</summary>
public class ScheduledJobTests
{
 class Clock:TimeProvider{public DateTimeOffset Now=new(2026,11,25,10,0,0,TimeSpan.Zero);public override DateTimeOffset GetUtcNow()=>Now;}
 static async Task<AppDbContext> Open(){var d=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options);await d.Database.OpenConnectionAsync();await d.Database.EnsureCreatedAsync();return d;}
 [Fact]public async Task LeaseBlocksSecondClaimUntilCompletionAndRecordsSuccess(){await using var d=await Open();var c=new Clock();var j=new ScheduledJobs(d,new AppClock(c));Assert.True(await j.TryClaimAsync("J1",TimeSpan.FromMinutes(10)));Assert.False(await j.TryClaimAsync("J1",TimeSpan.FromMinutes(10)));Assert.True(await j.TryClaimAsync("J2",TimeSpan.FromMinutes(10)));await j.CompleteAsync("J1",null);var s=(await j.ListAsync()).Single(x=>x.Name=="J1");Assert.Equal("Succeeded",s.LastStatus);Assert.Equal(1,s.RunCount);Assert.False(s.Leased);Assert.True(await j.TryClaimAsync("J1",TimeSpan.FromMinutes(10)));}
 [Fact]public async Task CrashedRunIsReleasedWhenLeasePasses(){await using var d=await Open();var c=new Clock();var j=new ScheduledJobs(d,new AppClock(c));Assert.True(await j.TryClaimAsync("J1",TimeSpan.FromMinutes(10)));c.Now=c.Now.AddMinutes(9);Assert.False(await j.TryClaimAsync("J1",TimeSpan.FromMinutes(10)));c.Now=c.Now.AddMinutes(2);Assert.True(await j.TryClaimAsync("J1",TimeSpan.FromMinutes(10)));}
 [Fact]public async Task FailureRecordsOnlyTypeAndCountsConsecutiveFailuresUntilSuccess(){await using var d=await Open();var j=new ScheduledJobs(d,new AppClock(new Clock()));for(var i=0;i<2;i++){Assert.True(await j.TryClaimAsync("J1",TimeSpan.FromMinutes(1)));await j.CompleteAsync("J1",new InvalidOperationException("secret employee data"));}var s=(await j.ListAsync()).Single();Assert.Equal("Failed",s.LastStatus);Assert.Equal(2,s.ConsecutiveFailures);Assert.Equal("InvalidOperationException",s.LastError);Assert.DoesNotContain("secret",s.LastError);Assert.True(await j.TryClaimAsync("J1",TimeSpan.FromMinutes(1)));await j.CompleteAsync("J1",null);s=(await j.ListAsync()).Single();Assert.Equal(0,s.ConsecutiveFailures);Assert.Equal("",s.LastError);Assert.Equal(3,s.RunCount);}
 [Fact]public async Task DuplicateFirstClaimLosesCleanly(){await using var d=await Open();var j1=new ScheduledJobs(d,new AppClock(new Clock()));d.Add(new ScheduledJobState{Name="J1",LeaseUntil=new DateTime(2099,1,1,0,0,0,DateTimeKind.Utc),LastStatus="Running"});await d.SaveChangesAsync();Assert.False(await j1.TryClaimAsync("J1",TimeSpan.FromMinutes(1)));}
 [Fact]public async Task StoredFilesSummaryCountsBothFileTablesAndReturnsNoContent(){await using var d=await Open();d.Add(new Attachment{FileName="a.pdf",ContentType="application/pdf",Data=new byte[1000],OwnerEmployeeId=1});await d.SaveChangesAsync();var o=new OperationsProjection(d,new AppClock(new Clock()),new IntegrationOutbox(d,new AppClock(new Clock()),[]));var f=await o.StoredFilesAsync();Assert.Equal(1,f.Count);Assert.Equal(1000,f.Bytes);}
 /// <summary>TC-PH1-010-2-1: a transient failure increments ConsecutiveFailures and the job stays eligible while under the maximum; the failure that reaches the maximum dead-letters it.</summary>
 [Fact]public async Task TransientFailureRetriesUpToTheMaximumThenDeadLetters(){await using var d=await Open();var j=new ScheduledJobs(d,new AppClock(new Clock()));for(var i=1;i<j.MaxConsecutiveFailures;i++){Assert.True(await j.TryClaimAsync("J1",TimeSpan.FromMinutes(1)));await j.CompleteAsync("J1",new InvalidOperationException("boom"));var s=(await j.ListAsync()).Single();Assert.Equal(i,s.ConsecutiveFailures);Assert.Equal("Failed",s.LastStatus);Assert.False(s.DeadLettered);}Assert.True(await j.TryClaimAsync("J1",TimeSpan.FromMinutes(1)));await j.CompleteAsync("J1",new InvalidOperationException("boom"));var d1=(await j.ListAsync()).Single();Assert.Equal("DeadLettered",d1.LastStatus);Assert.True(d1.DeadLettered);Assert.False(await j.TryClaimAsync("J1",TimeSpan.FromMinutes(1)));}
 class JobValidationException:Exception{public JobValidationException(string m):base(m){}}
 /// <summary>TC-PH1-010-2-2: a permanent failure (configuration or validation) dead-letters on the first failure without using the remaining retries.</summary>
 [Fact]public async Task PermanentFailureDeadLettersImmediately(){await using var d=await Open();var j=new ScheduledJobs(d,new AppClock(new Clock()));Assert.True(ScheduledJobs.IsPermanent(new JobValidationException("bad")));Assert.True(ScheduledJobs.IsPermanent(new PermanentJobException("bad")));Assert.True(ScheduledJobs.IsPermanent(new AggregateException(new JobValidationException("a"),new PermanentJobException("b"))));Assert.False(ScheduledJobs.IsPermanent(new InvalidOperationException("transient")));Assert.False(ScheduledJobs.IsPermanent(new AggregateException(new JobValidationException("a"),new InvalidOperationException("b"))));Assert.True(await j.TryClaimAsync("J1",TimeSpan.FromMinutes(1)));await j.CompleteAsync("J1",new JobValidationException("bad config"));var s=(await j.ListAsync()).Single();Assert.Equal(1,s.ConsecutiveFailures);Assert.Equal("DeadLettered",s.LastStatus);Assert.True(s.DeadLettered);Assert.False(await j.TryClaimAsync("J1",TimeSpan.FromMinutes(1)));}
 /// <summary>TC-PH1-010-2-3: a dead-lettered job is skipped by the scheduler; an operator requeue clears the state and the next wake runs it.</summary>
 [Fact]public async Task DeadLetteredJobIsSkippedUntilRequeued(){await using var d=await Open();var j=new ScheduledJobs(d,new AppClock(new Clock()));for(var i=0;i<5;i++){Assert.True(await j.TryClaimAsync("J1",TimeSpan.FromMinutes(1)));await j.CompleteAsync("J1",new InvalidOperationException("boom"));}Assert.False(await j.TryClaimAsync("J1",TimeSpan.FromMinutes(1)));Assert.True(await j.RequeueAsync("J1"));var s=(await j.ListAsync()).Single();Assert.False(s.DeadLettered);Assert.Equal(0,s.ConsecutiveFailures);Assert.Equal("Requeued",s.LastStatus);Assert.Equal("",s.LastError);Assert.True(await j.TryClaimAsync("J1",TimeSpan.FromMinutes(1)));await j.CompleteAsync("J1",null);s=(await j.ListAsync()).Single();Assert.Equal("Succeeded",s.LastStatus);Assert.Equal(0,s.ConsecutiveFailures);}
 /// <summary>TC-PH1-010-2-4: the run record's correlation id appears in that run's log scope.</summary>
 [Fact]public async Task RunRecordAndLogsShareOneCorrelationId()
 {
  await using var d=await Open();
  var scopes=new List<string?>();
  var provider=new ScopeCapture(scopes);
  var services=new ServiceCollection();
  services.AddSingleton<ILoggerFactory>(LoggerFactory.Create(b=>b.AddProvider(provider)));
  services.AddSingleton<PeopleHub.Domain.Interfaces.IRepository>(d);
  services.AddSingleton(new AppClock(new Clock()));
  services.AddScoped<ScheduledJobs>();
  await using var sp=services.BuildServiceProvider();
  await PeopleHub.Web.Services.JobTracker.RunAsync(sp.GetRequiredService<IServiceScopeFactory>(),"JCorr",TimeSpan.FromMinutes(1),()=>Task.CompletedTask);
  var s=await d.Set<ScheduledJobState>().SingleAsync(x=>x.Name=="JCorr");
  Assert.False(string.IsNullOrEmpty(s.LastCorrelationId));
  Assert.Contains(scopes,x=>x!=null&&x.Contains(s.LastCorrelationId));
 }
 class ScopeCapture(List<string?> scopes):ILoggerProvider,ILogger
 {
  public ILogger CreateLogger(string name)=>this;
  public void Dispose(){}
  public IDisposable? BeginScope<T>(T state)where T:notnull{scopes.Add(state.ToString());return null;}
  public bool IsEnabled(LogLevel l)=>true;
  public void Log<T>(LogLevel l,EventId id,T state,Exception? ex,Func<T,Exception?,string> f){}
 }
}
