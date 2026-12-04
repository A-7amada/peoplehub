namespace PeopleHub.Web.Composition;

/// <summary>Service registrations for the Operations module (one extension per module, ADR-0006). Program.cs only calls it.</summary>
public static class OperationsModule
{
    public static IServiceCollection AddOperationsModule(this IServiceCollection s)
    {
        s.AddScoped<PeopleHub.Application.Modules.Operations.IntegrationOutbox>();
        // PH1-010: bounded retry maximum, default 5 (illustrative, not final); JOB_MAX_FAILURES overrides.
        s.AddScoped(sp =>
        {
            var jobs = Microsoft.Extensions.DependencyInjection.ActivatorUtilities.CreateInstance<PeopleHub.Application.Modules.Operations.ScheduledJobs>(sp);
            var cfg = sp.GetService<IConfiguration>()?["JOB_MAX_FAILURES"];
            if (int.TryParse(cfg, out var max) && max > 0) jobs.MaxConsecutiveFailures = max;
            return jobs;
        });
        // PH1-011: in-process per-job counters (failures total, last success); one per app like RequestMetrics.
        s.AddSingleton<PeopleHub.Application.Modules.Operations.JobMetrics>();
        s.AddScoped<PeopleHub.Application.Modules.Operations.OperationsProjection>();
        s.AddScoped<PeopleHub.Application.Modules.Operations.RetentionReview>();
        s.AddScoped<PeopleHub.Application.Modules.Operations.IntegrationRegistry>();
        // D2: the PeopleHub side of the LedgerHub contract. One sender instance per contract event type.
        s.AddScoped<PeopleHub.Application.Common.ILedgerHttp, PeopleHub.Web.Services.LedgerHttp>();
        s.AddScoped<PeopleHub.Application.Modules.Operations.LedgerHubService>();
        foreach (var t in new[] { "employee.upsert", "employee.terminate", "costcentre.upsert", "payroll.posted" })
            s.AddScoped<PeopleHub.Application.Modules.Operations.IIntegrationHandler>(sp =>
                new PeopleHub.Application.Modules.Operations.LedgerHubSender(t,
                    sp.GetRequiredService<PeopleHub.Domain.Interfaces.IRepository>(),
                    sp.GetRequiredService<PeopleHub.Application.Common.ILedgerHttp>()));
        s.AddScoped<PeopleHub.Application.Common.Events.IDomainEventHandler<PeopleHub.Application.Common.Events.EmployeeLedgerUpserted>, PeopleHub.Application.Modules.Operations.LedgerEmployeeSyncHandler>();
        s.AddScoped<PeopleHub.Application.Common.Events.IDomainEventHandler<PeopleHub.Application.Common.Events.EmployeeStatusChanged>, PeopleHub.Application.Modules.Operations.LedgerEmployeeSyncHandler>();
        s.AddScoped<PeopleHub.Application.Common.Events.IDomainEventHandler<PeopleHub.Application.Common.Events.PayrollFinalized>, PeopleHub.Application.Modules.Operations.LedgerPayrollPostedHandler>();
        return s;
    }
}
