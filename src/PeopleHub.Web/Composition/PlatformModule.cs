namespace PeopleHub.Web.Composition;

/// <summary>Service registrations for the Platform module (one extension per module, ADR-0006). Program.cs only calls it.</summary>
public static class PlatformModule
{
    public static IServiceCollection AddPlatformModule(this IServiceCollection s)
    {
        s.AddScoped<PeopleHub.Application.Modules.Platform.AttachmentService>();
        s.AddScoped<PeopleHub.Application.Modules.Platform.DelegationService>();
        s.AddScoped<PeopleHub.Application.Modules.Platform.SettingsService>();
        s.AddScoped<PeopleHub.Application.Modules.Platform.DeviceService>();
        s.AddScoped<PeopleHub.Application.Modules.Platform.EmailService>();
        s.AddScoped<PeopleHub.Application.Modules.Platform.AccountService>();
        return s;
    }
}
