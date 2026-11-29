namespace PeopleHub.Web.Composition;

/// <summary>Service registrations for the Requests module (one extension per module, ADR-0006). Program.cs only calls it.</summary>
public static class RequestsModule
{
    public static IServiceCollection AddRequestsModule(this IServiceCollection s)
    {
        s.AddScoped<PeopleHub.Application.Modules.Requests.ApprovalReminders>();
        s.AddScoped<PeopleHub.Application.Modules.Requests.ApprovalService>();
        s.AddScoped<PeopleHub.Application.Modules.Requests.WorkflowDrafts>();
        s.AddScoped<PeopleHub.Application.Modules.Requests.WorkflowService>();
        s.AddScoped<PeopleHub.Application.Modules.Requests.AdminService>();
        return s;
    }
}
