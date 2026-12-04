namespace PeopleHub.Web.Composition;

/// <summary>Service registrations for the Payroll module (one extension per module, ADR-0006). Program.cs only calls it.</summary>
public static class PayrollModule
{
    public static IServiceCollection AddPayrollModule(this IServiceCollection s)
    {
        s.AddScoped<PeopleHub.Application.Modules.Payroll.PayrollService>();
        s.AddScoped<PeopleHub.Application.Modules.Payroll.PayrollJournals>();
        s.AddScoped<PeopleHub.Application.Modules.Payroll.PayrollAdjustments>();
        s.AddScoped<PeopleHub.Application.Modules.Payroll.PayrollAnomalies>();
        s.AddScoped<PeopleHub.Application.Modules.Payroll.PayrollSimulator>();
        s.AddScoped<PeopleHub.Application.Modules.Payroll.SalaryStructures>();
        s.AddScoped<PeopleHub.Application.Modules.Payroll.BankReconciliation>();
        return s;
    }
}
