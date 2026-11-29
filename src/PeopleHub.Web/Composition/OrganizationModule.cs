namespace PeopleHub.Web.Composition;

/// <summary>Service registrations for the Organization module (one extension per module, ADR-0006). Program.cs only calls it.</summary>
public static class OrganizationModule
{
    public static IServiceCollection AddOrganizationModule(this IServiceCollection s)
    {
        s.AddScoped<PeopleHub.Application.Modules.Organization.OrgService>();
        s.AddScoped<PeopleHub.Application.Modules.Organization.HolidayService>();
        s.AddScoped<PeopleHub.Application.Modules.Organization.HeadcountPlan>();
        return s;
    }
}
