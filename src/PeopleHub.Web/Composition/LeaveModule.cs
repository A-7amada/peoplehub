namespace PeopleHub.Web.Composition;

/// <summary>Service registrations for the Leave module (one extension per module, ADR-0006). Program.cs only calls it.</summary>
public static class LeaveModule
{
    public static IServiceCollection AddLeaveModule(this IServiceCollection s)
    {
        s.AddScoped<PeopleHub.Application.Modules.Leave.LeavePolicyService>();
        s.AddScoped<PeopleHub.Application.Modules.Leave.LeaveService>();
        s.AddScoped<PeopleHub.Application.Modules.Leave.LeaveCalendar>();
        s.AddScoped<PeopleHub.Application.Modules.Leave.LeaveEncashments>();
        s.AddScoped<PeopleHub.Application.Modules.Leave.LeaveRollover>();
        s.AddScoped<PeopleHub.Application.Modules.Leave.LeaveBalanceTools>();
        return s;
    }
}
