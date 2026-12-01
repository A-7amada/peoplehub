using PeopleHub.Domain.Entities;
using PeopleHub.Domain.Interfaces;
using PeopleHub.Application.Common;
namespace PeopleHub.Application.Modules.Operations;
public record JobStatus(string Name,string LastStatus,DateTime? LastStartedAt,DateTime? LastFinishedAt,int ConsecutiveFailures,long RunCount,string LastError,bool Leased,bool DeadLettered,string LastCorrelationId);
/// <summary>Marks a job failure as permanent (configuration or validation): the job dead-letters on the first failure instead of using its retries. Anything else is treated as transient and retried up to the bounded maximum.</summary>
public class PermanentJobException:Exception
{
 public PermanentJobException(string message):base(message){}
 public PermanentJobException(string message,Exception inner):base(message,inner){}
}
/// <summary>ARC-004: durable run records and a lease for the in-process maintenance jobs. A lease stops two loops or two instances running one job at once; a crashed run is released when its lease passes, so the next wake runs the job again (the jobs themselves are date-based and idempotent). It is not an external scheduler: nothing runs while the host sleeps. PH1-010: failures retry with a bounded policy; permanent failures (configuration and validation) dead-letter immediately, and a dead-lettered job is excluded from automatic runs until an authorized operator requeues it.</summary>
public class ScheduledJobs(IRepository repo,AppClock clock)
{
 /// <summary>Bounded retry budget: consecutive failures before a job dead-letters. Default 5 (illustrative, not final); set from configuration in composition.</summary>
 public int MaxConsecutiveFailures {get;set;}=5;
 /// <summary>The exception type decides transient vs permanent: configuration and validation errors are permanent.</summary>
 public static bool IsPermanent(Exception ex)
 {
  if(ex is AggregateException agg)return agg.InnerExceptions.Count>0&&agg.InnerExceptions.All(IsPermanent);
  var n=ex.GetType().Name;
  return ex is PermanentJobException||n.Contains("Configuration")||n.Contains("Validation");
 }
 public async Task<bool> TryClaimAsync(string name,TimeSpan lease)
 {
  var now=clock.UtcNow;
  var s=await repo.FirstOrDefaultAsync(repo.Query<ScheduledJobState>().Where(x=>x.Name==name));
  if(s==null){s=new ScheduledJobState{Name=name};repo.Add(s);}
  else if(s.DeadLettered||(s.LeaseUntil!=null&&s.LeaseUntil>now))return false;
  s.LeaseUntil=now+lease;s.LastStartedAt=now;s.LastStatus="Running";
  try{await repo.SaveAsync();return true;}
  catch(Exception ex) when(ex.GetType().Name.StartsWith("DbUpdate")){return false;}
 }
 public async Task CompleteAsync(string name,Exception? error,string? correlationId=null)
 {
  var s=await repo.FirstOrDefaultAsync(repo.Query<ScheduledJobState>().Where(x=>x.Name==name));
  if(s==null)return;
  s.LastFinishedAt=clock.UtcNow;s.LeaseUntil=null;s.RunCount++;
  if(correlationId!=null)s.LastCorrelationId=correlationId;
  if(error==null){s.LastStatus="Succeeded";s.LastError="";s.ConsecutiveFailures=0;}
  else
  {
   s.LastError=error.GetType().Name;s.ConsecutiveFailures++;
   if(IsPermanent(error)||s.ConsecutiveFailures>=MaxConsecutiveFailures){s.DeadLettered=true;s.LastStatus="DeadLettered";}
   else s.LastStatus="Failed";
  }
  await repo.SaveAsync();
 }
 /// <summary>Operator requeue: clears the dead-letter, the failure counter and any leftover lease so the next scheduler wake runs the job again.</summary>
 public async Task<bool> RequeueAsync(string name)
 {
  var s=await repo.FirstOrDefaultAsync(repo.Query<ScheduledJobState>().Where(x=>x.Name==name));
  if(s==null)return false;
  s.DeadLettered=false;s.ConsecutiveFailures=0;s.LeaseUntil=null;s.LastStatus="Requeued";s.LastError="";
  await repo.SaveAsync();return true;
 }
 public async Task<List<JobStatus>> ListAsync()
 {
  var now=clock.UtcNow;
  var rows=await repo.ToListAsync(repo.Query<ScheduledJobState>().OrderBy(x=>x.Name));
  return rows.Select(x=>new JobStatus(x.Name,x.LastStatus,x.LastStartedAt,x.LastFinishedAt,x.ConsecutiveFailures,x.RunCount,x.LastError,x.LeaseUntil!=null&&x.LeaseUntil>now,x.DeadLettered,x.LastCorrelationId)).ToList();
 }
}
