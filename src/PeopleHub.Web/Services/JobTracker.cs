using Microsoft.Extensions.Logging;
using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Operations;
namespace PeopleHub.Web.Services;
/// <summary>ARC-004: wraps a maintenance job with a persisted lease and run record. Claim and completion use their own scopes so a failed job cannot leak tracked changes into the record. PH1-010: every run gets a correlation id, stored on the run record and carried in the run's log scope so one run's log entries can be found together.</summary>
public static class JobTracker
{
 public static async Task RunAsync(IServiceScopeFactory scopes,string name,TimeSpan lease,Func<Task> run)
 {
  using(var scope=scopes.CreateScope()){if(!await scope.ServiceProvider.GetRequiredService<ScheduledJobs>().TryClaimAsync(name,lease))return;}
  var correlationId=Guid.NewGuid().ToString("N")[..12];
  ILogger? log=null;
  try{using var scope=scopes.CreateScope();log=scope.ServiceProvider.GetService<ILoggerFactory>()?.CreateLogger("PeopleHub.Jobs");}catch{}
  Exception? error=null;
  using(log?.BeginScope("Job {Job} correlation {CorrelationId}",name,correlationId))
  {
   try{log?.LogInformation("Job {Job} started",name);await run();}
   catch(Exception ex){error=ex;log?.LogError(ex,"Job {Job} failed",name);}
   try{using var scope=scopes.CreateScope();await scope.ServiceProvider.GetRequiredService<ScheduledJobs>().CompleteAsync(name,error,correlationId);scope.ServiceProvider.GetService<JobMetrics>()?.RecordRun(name,error==null,scope.ServiceProvider.GetRequiredService<AppClock>().UtcNow);}catch{}
   if(error!=null)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
  }
 }
 public static Func<IServiceProvider,Task> Track(IServiceScopeFactory scopes,string name,Func<IServiceProvider,Task> run)=>sp=>RunAsync(scopes,name,TimeSpan.FromMinutes(10),()=>run(sp));
}
