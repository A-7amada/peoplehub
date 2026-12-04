using PeopleHub.Domain.Entities;
using PeopleHub.Domain.Interfaces;
using PeopleHub.Application.Common;
using PeopleHub.Application.Common.Events;
namespace PeopleHub.Application.Modules.Operations;

/// <summary>US-D2-005: reacts to employee saves (upsert) and status changes (terminate) so the Employees module never references Operations.
/// Handler contract: business failures are swallowed by the dispatcher; a missing or disabled link just skips.</summary>
public class LedgerEmployeeSyncHandler(IRepository repo, LedgerHubService ledger, AppClock clock) :
    IDomainEventHandler<EmployeeLedgerUpserted>, IDomainEventHandler<EmployeeStatusChanged>
{
    public async Task HandleAsync(EmployeeLedgerUpserted e, CancellationToken ct)
    {
        var emp = await repo.FirstOrDefaultAsync(repo.Query<Employee>().Where(x => x.Id == e.EmployeeId));
        if (emp == null) return;
        if (await ledger.EnqueueEmployeeUpsertAsync(emp)) await repo.SaveAsync();
    }

    public async Task HandleAsync(EmployeeStatusChanged e, CancellationToken ct)
    {
        if (e.To is not (EmployeeStatus.Terminated or EmployeeStatus.Resigned or EmployeeStatus.Retired)) return;
        if (await ledger.EnqueueEmployeeTerminateAsync(e.EmployeeId, clock.Today)) await repo.SaveAsync();
    }
}

/// <summary>US-D2-003: queues payroll.posted when a run is finalized. A missing mapping is recorded on the posting row (the run page
/// shows it and the admin retries after fixing the mapping); it never throws, so finalization itself is unaffected.</summary>
public class LedgerPayrollPostedHandler(IRepository repo, LedgerHubService ledger) : IDomainEventHandler<PayrollFinalized>
{
    public async Task HandleAsync(PayrollFinalized e, CancellationToken ct)
    {
        var run = await repo.FirstOrDefaultAsync(repo.Query<PayrollRun>().Where(x => x.Id == e.RunId));
        if (run == null || run.CalculationVersion != e.CalcVersion) return;
        await ledger.PostPayrollRunAsync(run, throwOnMappingMissing: false, "system");
    }
}
