namespace PeopleHub.Web.Composition;

/// <summary>Service registrations for the Relations module (one extension per module, ADR-0006). Program.cs only calls it.</summary>
public static class RelationsModule
{
    public static IServiceCollection AddRelationsModule(this IServiceCollection s)
    {
        s.AddScoped<PeopleHub.Application.Modules.Relations.GrievanceIntake>();
        s.AddScoped<PeopleHub.Application.Modules.Relations.EmployeeRelations>();
        return s;
    }
}
