namespace PeopleHub.Web.Composition;

/// <summary>Service registrations for the Reporting module (one extension per module, ADR-0006). Program.cs only calls it.</summary>
public static class ReportingModule
{
    public static IServiceCollection AddReportingModule(this IServiceCollection s)
    {
        s.AddScoped<PeopleHub.Application.Modules.Reporting.ReportService>();
        s.AddScoped<PeopleHub.Application.Modules.Reporting.ReportBuilderService>();
        return s;
    }
}
