namespace PeopleHub.Web.Composition;

/// <summary>Service registrations for the Employees module (one extension per module, ADR-0006). Program.cs only calls it.</summary>
public static class EmployeesModule
{
    public static IServiceCollection AddEmployeesModule(this IServiceCollection s)
    {
        s.AddScoped<PeopleHub.Application.Modules.Employees.EmployeeService>();
        s.AddScoped<PeopleHub.Application.Modules.Employees.EmployeeImportValidation>();
        s.AddScoped<PeopleHub.Application.Modules.Employees.EmployeeImportBatches>();
        s.AddScoped<PeopleHub.Application.Modules.Employees.EmployeeLifecycle>();
        s.AddScoped<PeopleHub.Application.Modules.Employees.AssetService>();
        s.AddScoped<PeopleHub.Application.Modules.Employees.RehireService>();
        s.AddScoped<PeopleHub.Application.Modules.Employees.LetterService>();
        s.AddScoped<PeopleHub.Application.Modules.Employees.EmployeeDocuments>();
        s.AddScoped<PeopleHub.Application.Modules.Employees.EmploymentTimeline>();
        s.AddScoped<PeopleHub.Application.Modules.Employees.ProfileChanges>();
        return s;
    }
}
