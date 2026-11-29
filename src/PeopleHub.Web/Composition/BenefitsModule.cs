namespace PeopleHub.Web.Composition;

/// <summary>Service registrations for the Benefits module (one extension per module, ADR-0006). Program.cs only calls it.</summary>
public static class BenefitsModule
{
    public static IServiceCollection AddBenefitsModule(this IServiceCollection s)
    {
        s.AddScoped<PeopleHub.Application.Modules.Benefits.BenefitService>();
        s.AddScoped<PeopleHub.Application.Modules.Benefits.BenefitClaims>();
        return s;
    }
}
