namespace PeopleHub.Web.Composition;

/// <summary>Service registrations for the Attendance module (one extension per module, ADR-0006). Program.cs only calls it.</summary>
public static class AttendanceModule
{
    public static IServiceCollection AddAttendanceModule(this IServiceCollection s)
    {
        s.AddScoped<PeopleHub.Application.Modules.Attendance.AttendanceExceptions>();
        s.AddScoped<PeopleHub.Application.Modules.Attendance.AttendanceService>();
        s.AddScoped<PeopleHub.Application.Modules.Attendance.MissionService>();
        s.AddScoped<PeopleHub.Application.Modules.Attendance.RemoteWorkService>();
        s.AddScoped<PeopleHub.Application.Modules.Attendance.LocationRetentionPurge>();
        s.AddScoped<PeopleHub.Application.Modules.Attendance.RemoteWorkReminders>();
        return s;
    }
}
