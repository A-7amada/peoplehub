namespace PeopleHub.Web.Composition;

/// <summary>Service registrations for the Operations module (one extension per module, ADR-0006). Program.cs only calls it.</summary>
public static class OperationsModule
{
    public static IServiceCollection AddOperationsModule(this IServiceCollection s)
    {
        s.AddScoped<PeopleHub.Application.Modules.Operations.IntegrationOutbox>();
        s.AddScoped<PeopleHub.Application.Modules.Operations.ScheduledJobs>();
        s.AddScoped<PeopleHub.Application.Modules.Operations.OperationsProjection>();
        s.AddScoped<PeopleHub.Application.Modules.Operations.RetentionReview>();
        s.AddScoped<PeopleHub.Application.Modules.Operations.IntegrationRegistry>();
        return s;
    }
}
