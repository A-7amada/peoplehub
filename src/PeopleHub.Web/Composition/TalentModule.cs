namespace PeopleHub.Web.Composition;

/// <summary>Service registrations for the Talent module (one extension per module, ADR-0006). Program.cs only calls it.</summary>
public static class TalentModule
{
    public static IServiceCollection AddTalentModule(this IServiceCollection s)
    {
        s.AddScoped<PeopleHub.Application.Modules.Talent.TrainingEvidence>();
        s.AddScoped<PeopleHub.Application.Modules.Talent.TrainingExpiry>();
        s.AddScoped<PeopleHub.Application.Modules.Talent.RecruitmentInterviews>();
        s.AddScoped<PeopleHub.Application.Modules.Talent.RecruitmentFiles>();
        s.AddScoped<PeopleHub.Application.Modules.Talent.RecruitmentOffers>();
        s.AddScoped<PeopleHub.Application.Modules.Talent.SkillsInventory>();
        s.AddScoped<PeopleHub.Application.Modules.Talent.TalentService>();
        s.AddScoped<PeopleHub.Application.Modules.Talent.PerfService>();
        return s;
    }
}
