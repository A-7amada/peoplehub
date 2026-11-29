namespace PeopleHub.Web.Composition;

/// <summary>Service registrations for the Identity module (one extension per module, ADR-0006). Program.cs only calls it.</summary>
public static class IdentityModule
{
    public static IServiceCollection AddIdentityModule(this IServiceCollection s)
    {
        s.AddScoped<PeopleHub.Application.Modules.Identity.AuthService>();
        s.AddScoped<PeopleHub.Application.Modules.Identity.SessionService>();
        return s;
    }
}
