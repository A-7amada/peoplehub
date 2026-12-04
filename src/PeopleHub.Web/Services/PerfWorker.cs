using PeopleHub.Application.Modules.Employees;
using PeopleHub.Application.Modules.Requests;
using PeopleHub.Application.Modules.Talent;
namespace PeopleHub.Web.Services;
public class PerfWorker(IServiceScopeFactory scopes, ILogger<PerfWorker> log) : BackgroundService
{
    public static async Task RunJobsAsync(IServiceScopeFactory scopes, IEnumerable<(string Name,Func<IServiceProvider,Task> Run)> jobs, Action<string,Exception> failed,CancellationToken stop)
    {
        foreach(var job in jobs)
        {
            if(stop.IsCancellationRequested)return;
            try
            {
                // A failed job must not leak tracked changes into another job.
                using var scope=scopes.CreateScope();
                await job.Run(scope.ServiceProvider);
            }
            catch(OperationCanceledException) when(stop.IsCancellationRequested){return;}
            catch(Exception ex){failed(job.Name,ex);}
        }
    }
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        (string Name,Func<IServiceProvider,Task> Run)[] jobs=[
            ("DocumentExpiry",JobTracker.Track(scopes,"DocumentExpiry",TenantJobs.PerTenant(scopes,sp=>sp.GetRequiredService<EmployeeDocuments>().AlertAsync()))),
            ("TrainingExpiry",JobTracker.Track(scopes,"TrainingExpiry",TenantJobs.PerTenant(scopes,sp=>sp.GetRequiredService<TrainingExpiry>().AlertAsync()))),
            ("ApprovalReminders",JobTracker.Track(scopes,"ApprovalReminders",TenantJobs.PerTenant(scopes,sp=>sp.GetRequiredService<ApprovalReminders>().RunAsync()))),
            ("EmploymentSchedule",JobTracker.Track(scopes,"EmploymentSchedule",TenantJobs.PerTenant(scopes,sp=>sp.GetRequiredService<EmploymentTimeline>().ApplyDueAsync()))),
            ("UsageMetering",JobTracker.Track(scopes,"UsageMetering",sp=>sp.GetRequiredService<PeopleHub.Infrastructure.Persistence.SubscriptionAdminService>().RecordCurrentMonthAsync(sp.GetRequiredService<PeopleHub.Application.Common.AppClock>().Today))),
            ("SubscriptionLifecycle",JobTracker.Track(scopes,"SubscriptionLifecycle",sp=>sp.GetRequiredService<PeopleHub.Infrastructure.Persistence.SubscriptionAdminService>().EvaluateAllAsync(DateTime.UtcNow.Date))),
            ("PerformanceMaintenance",JobTracker.Track(scopes,"PerformanceMaintenance",TenantJobs.PerTenant(scopes,sp=>sp.GetRequiredService<PerfService>().MaintainAsync()))),
            ("IntegrationOutbox",JobTracker.Track(scopes,"IntegrationOutbox",TenantJobs.PerTenant(scopes,sp=>sp.GetRequiredService<PeopleHub.Application.Modules.Operations.IntegrationOutbox>().ProcessDueAsync()))),
            ("RemoteWorkReminders",JobTracker.Track(scopes,"RemoteWorkReminders",TenantJobs.PerTenant(scopes,sp=>sp.GetRequiredService<PeopleHub.Application.Modules.Attendance.RemoteWorkReminders>().RunAsync()))),
            ("LocationRetentionPurge",JobTracker.Track(scopes,"LocationRetentionPurge",TenantJobs.PerTenant(scopes,sp=>sp.GetRequiredService<PeopleHub.Application.Modules.Attendance.LocationRetentionPurge>().PurgeAsync())))];
        while (!stop.IsCancellationRequested)
        {
            await RunJobsAsync(scopes,jobs,(name,ex)=>log.LogWarning(ex,"Maintenance job {Job} deferred",name),stop);
            try{await Task.Delay(TimeSpan.FromMinutes(15),stop);}
            catch(OperationCanceledException) when(stop.IsCancellationRequested){break;}
        }
    }
}
