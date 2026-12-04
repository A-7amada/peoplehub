using System.Text.Json;
using PeopleHub.Domain.Entities;
using PeopleHub.Domain.Interfaces;
using PeopleHub.Application.Common;
using PeopleHub.Application.Common.Tenancy;
namespace PeopleHub.Application.Modules.Operations;

/// <summary>US-D2-001..007: the PeopleHub side of the LedgerHub contract (docs/contracts/v1/events.json, LedgerHub ADR-003).
/// Pairing, account mapping, event enqueue (employee master sync, cost centres, payroll posting) and posting status.
/// Secrets never appear in logs, audits or views: the connection row stores them in encrypted columns and every audit line names the action only.</summary>
public class LedgerHubService(IRepository repo, ICurrentUser me, AuditService audit, AppClock clock, ILedgerHttp http, IntegrationOutbox outbox, ITenantContext tenant)
{
    void Guard() { if (!me.Can(Perm.AdmSettings)) throw new DomainException("err.forbidden"); }

    public Task<LedgerHubConnection?> ConnectionAsync() =>
        repo.FirstOrDefaultAsync(repo.Query<LedgerHubConnection>());

    public Task<List<LedgerAccountMapping>> MappingsAsync() =>
        repo.ToListAsync(repo.Query<LedgerAccountMapping>().OrderBy(x => x.Component));

    public Task<List<LedgerPayrollPosting>> PostingsAsync(int take = 50) =>
        repo.ToListAsync(repo.Query<LedgerPayrollPosting>().OrderByDescending(x => x.Id).Take(take));

    /// <summary>US-D2-001: pair with LedgerHub using the one-time code a LedgerHub admin created. The returned key and secret are
    /// written once into encrypted columns; they are never returned, shown or logged. A previous link is replaced (rotation on the LedgerHub side kills the old key).</summary>
    public Task PairAsync(string baseUrl, string companyId, string code) => repo.AtomicAsync(async () =>
    {
        Guard();
        baseUrl = (baseUrl ?? "").Trim().TrimEnd('/');
        companyId = (companyId ?? "").Trim(); code = (code ?? "").Trim();
        if (!baseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && !baseUrl.StartsWith("http://localhost", StringComparison.OrdinalIgnoreCase))
            throw new DomainException("err.ledgerUrl");
        if (companyId.Length is < 1 or > 100 || code.Length is < 4 or > 100) throw new DomainException("err.required");
        var (status, body) = await http.PostJsonAsync(baseUrl + "/api/v1/pair", JsonSerializer.Serialize(new { code, companyId }));
        if (status is < 200 or > 299) throw new DomainException("err.ledgerPair");
        using var doc = JsonDocument.Parse(body);
        var keyId = doc.RootElement.GetProperty("keyId").GetString() ?? "";
        var apiKey = doc.RootElement.GetProperty("apiKey").GetString() ?? "";
        var secret = doc.RootElement.GetProperty("signingSecret").GetString() ?? "";
        if (keyId.Length == 0 || apiKey.Length == 0 || secret.Length == 0) throw new DomainException("err.ledgerPair");
        var old = await ConnectionAsync();
        if (old != null) repo.Remove(old);
        repo.Add(new LedgerHubConnection
        {
            BaseUrl = baseUrl, CompanyId = companyId, KeyId = keyId, ApiKey = apiKey, SigningSecret = secret,
            Status = "Enabled", PairedAt = clock.UtcNow, PairedBy = me.Email, Actor = me.Email, At = clock.UtcNow
        });
        audit.Log("Pair", "LedgerHub", companyId, "Paired with LedgerHub (credentials stored encrypted, never shown)");
        await repo.SaveAsync();
    });

    public Task SetEnabledAsync(bool enabled) => repo.AtomicAsync(async () =>
    {
        Guard();
        var c = await ConnectionAsync() ?? throw new DomainException("err.notFound");
        c.Status = enabled ? "Enabled" : "Disabled"; c.Actor = me.Email; c.At = clock.UtcNow;
        audit.Log("Update", "LedgerHub", c.CompanyId, enabled ? "Link enabled" : "Link disabled");
        await repo.SaveAsync();
    });

    public Task SetMappingAsync(string component, string accountCode) => repo.AtomicAsync(async () =>
    {
        Guard();
        component = (component ?? "").Trim(); accountCode = (accountCode ?? "").Trim();
        if (!LedgerComponents.Names.Contains(component) || accountCode.Length is < 1 or > 40) throw new DomainException("err.required");
        var m = await repo.FirstOrDefaultAsync(repo.Query<LedgerAccountMapping>().Where(x => x.Component == component));
        if (m == null) repo.Add(new LedgerAccountMapping { Component = component, AccountCode = accountCode, Actor = me.Email, At = clock.UtcNow });
        else { m.AccountCode = accountCode; m.Actor = me.Email; m.At = clock.UtcNow; }
        audit.Log("Update", "LedgerMapping", component, $"Mapped to account {accountCode}");
        await repo.SaveAsync();
    });

    public Task DeleteMappingAsync(int id) => repo.AtomicAsync(async () =>
    {
        Guard();
        var m = await repo.FirstOrDefaultAsync(repo.Query<LedgerAccountMapping>().Where(x => x.Id == id)) ?? throw new DomainException("err.notFound");
        repo.Remove(m);
        audit.Log("Delete", "LedgerMapping", m.Component, "Mapping removed");
        await repo.SaveAsync();
    });

    /// <summary>US-D2-005: enqueue employee.upsert for every active employee (backfill after pairing). PeopleHub is the master for employees.</summary>
    public async Task<int> SyncAllEmployeesAsync()
    {
        Guard();
        var emps = await repo.ToListAsync(repo.Query<Employee>().Where(x => x.Status == EmployeeStatus.Active));
        var n = 0;
        foreach (var e in emps) if (await EnqueueEmployeeUpsertAsync(e)) n++;
        if (n > 0) { audit.Log("Sync", "LedgerHub", "employees", $"Queued {n} employee upserts"); await repo.SaveAsync(); }
        return n;
    }

    /// <summary>US-D2-005: enqueue an employee.upsert when the link is enabled. Returns false when there is nothing to send to.</summary>
    public async Task<bool> EnqueueEmployeeUpsertAsync(Employee e)
    {
        var c = await ConnectionAsync();
        if (c == null || c.Status != "Enabled") return false;
        var dept = await repo.FirstOrDefaultAsync(repo.Query<Department>().Where(d => d.Id == e.DepartmentId));
        var evt = $"ph{tenant.TenantId}-emp-{e.Id}-{Guid.NewGuid():N}";
        return await outbox.EnqueueAsync("employee.upsert", LedgerHubPayloads.SchemaVersion, evt,
            LedgerHubPayloads.BuildEmployeeUpsert(evt, ExternalId(e.Id), e, dept?.CostCenter));
    }

    public async Task<bool> EnqueueEmployeeTerminateAsync(int employeeId, DateTime date)
    {
        var c = await ConnectionAsync();
        if (c == null || c.Status != "Enabled") return false;
        var ext = ExternalId(employeeId);
        return await outbox.EnqueueAsync("employee.terminate", LedgerHubPayloads.SchemaVersion, $"emp-term-{tenant.TenantId}-{employeeId}-{date:yyyyMMdd}",
            LedgerHubPayloads.BuildEmployeeTerminate($"ph{tenant.TenantId}-term-{employeeId}-{date:yyyyMMdd}", ext, date));
    }

    /// <summary>US-D2-005: cost centres known to PeopleHub are pushed so payroll lines resolve on the LedgerHub side.</summary>
    public async Task<bool> EnqueueCostCentreAsync(Department d)
    {
        var c = await ConnectionAsync();
        if (c == null || c.Status != "Enabled" || string.IsNullOrWhiteSpace(d.CostCenter)) return false;
        var evt = $"ph{tenant.TenantId}-cc-{Guid.NewGuid():N}";
        return await outbox.EnqueueAsync("costcentre.upsert", LedgerHubPayloads.SchemaVersion, evt,
            LedgerHubPayloads.BuildCostCentreUpsert(evt, d.CostCenter, d.NameAr, d.Name));
    }

    /// <summary>Loads a finalized run for a posting retry from the integrations page (admin action, guarded).</summary>
    public async Task<PayrollRun?> LoadRunForPostingAsync(int runId)
    {
        Guard();
        return await repo.FirstOrDefaultAsync(repo.Query<PayrollRun>().Where(x => x.Id == runId && x.IsLocked));
    }

    /// <summary>US-D2-003: enqueue payroll.posted for a finalized run. Idempotency key = tenant + run + calculation version, so a
    /// replayed finalize cannot double-post and a correction (higher version) posts again so LedgerHub reverses the earlier journal.
    /// TC-D2-004: a missing account mapping blocks the posting with a clear error and records it on the run; payroll itself is never blocked.</summary>
    public async Task<LedgerPayrollPosting> PostPayrollRunAsync(PayrollRun r, bool throwOnMappingMissing, string actor)
    {
        var existing = await repo.FirstOrDefaultAsync(repo.Query<LedgerPayrollPosting>().Where(x => x.RunId == r.Id && x.CalcVersion == r.CalculationVersion));
        if (existing != null && existing.Status is "Queued" or "Delivered" or "Duplicate") return existing;
        var posting = existing ?? new LedgerPayrollPosting { RunId = r.Id, CalcVersion = r.CalculationVersion };
        posting.Actor = actor; posting.At = clock.UtcNow;
        string? blockError = null;
        var c = await ConnectionAsync();
        if (c == null || c.Status != "Enabled")
        {
            posting.Status = "Off"; posting.Detail = "LedgerHub link not enabled"; posting.EventKey = "";
        }
        else
        {
            var lines = await repo.ToListAsync(repo.Query<PayrollLine>().Where(l => l.RunId == r.Id));
            var pack = CountryPacks.Resolve("EG", new DateTime(r.Year, r.Month, 1));
            var mapped = (await MappingsAsync()).Select(x => x.Component).ToHashSet();
            var used = UsedComponents(lines);
            var missing = used.Where(x => !mapped.Contains(x)).ToArray();
            if (missing.Length > 0)
            {
                posting.Status = "MappingMissing"; posting.Detail = "Missing account mapping: " + string.Join(", ", missing); posting.EventKey = "";
                if (throwOnMappingMissing) blockError = "err.ledgerMapping";
            }
            else
            {
                var key = $"payroll-{tenant.TenantId}-{r.Id}-v{r.CalculationVersion}";
                var payload = LedgerHubPayloads.BuildPayrollPosted(key, $"run-{r.Year}-{r.Month:00}", $"{r.Year}-{r.Month:00}",
                    r.CalculationVersion, "EGP", lines, pack, out var totalDebit, out var net);
                await outbox.EnqueueAsync("payroll.posted", LedgerHubPayloads.SchemaVersion, key, payload);
                posting.Status = "Queued"; posting.Detail = $"{lines.Count} lines, total {totalDebit:0.00}"; posting.EventKey = key;
                posting.TotalDebit = totalDebit; posting.NetPayable = net;
            }
        }
        Track(posting);
        await repo.SaveAsync(); // single save: the posting row and the outbox event commit together (ARC-003)
        if (blockError != null) throw new DomainException(blockError);
        return posting;

        void Track(LedgerPayrollPosting p) { if (p.Id == 0) repo.Add(p); }
    }

    /// <summary>Components this run actually uses (non-zero totals), the set the mapping must cover (US-D2-002).</summary>
    static string[] UsedComponents(IReadOnlyList<PayrollLine> lines)
    {
        var used = new List<string> { LedgerComponents.Basic, LedgerComponents.NetPayable };
        if (lines.Any(l => l.Allowances + l.Bonus + l.MissionAllowance != 0)) used.Add(LedgerComponents.Allowances);
        if (lines.Any(l => l.Overtime != 0)) used.Add(LedgerComponents.Overtime);
        if (lines.Any(l => l.Insurance != 0)) { used.Add(LedgerComponents.EmployerInsurance); used.Add(LedgerComponents.EmployerInsuranceDue); used.Add(LedgerComponents.EmployeeInsurance); }
        if (lines.Any(l => l.Tax + l.Martyrs != 0)) used.Add(LedgerComponents.Tax);
        if (lines.Any(l => l.AdvanceInstallment != 0)) used.Add(LedgerComponents.Advances);
        return used.ToArray();
    }

    public string ExternalId(int employeeId) => $"ph{tenant.TenantId}-{employeeId}";

}

/// <summary>US-D2-001: delivers one outbox event to LedgerHub with the contract headers (X-LedgerHub-Key-Id, X-LedgerHub-Key,
/// X-LedgerHub-Signature = hex HMAC-SHA256 of the raw body). One instance per event type. US-D2-007: any non-success response throws,
/// so the outbox retries with backoff and dead-letters after 5 attempts; payroll never waits on LedgerHub.</summary>
public class LedgerHubSender(string eventType, IRepository repo, ILedgerHttp http) : IIntegrationHandler
{
    public string EventType => eventType;
    public int SchemaVersion => LedgerHubPayloads.SchemaVersion;

    public async Task HandleAsync(IntegrationEvent e)
    {
        var c = await repo.FirstOrDefaultAsync(repo.Query<LedgerHubConnection>());
        if (c == null || c.Status != "Enabled") return; // unpaired or switched off: the event is dropped, not retried
        var signature = Convert.ToHexString(System.Security.Cryptography.HMACSHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(c.SigningSecret), System.Text.Encoding.UTF8.GetBytes(e.Payload))).ToLowerInvariant();
        var (status, _) = await http.PostJsonAsync(c.BaseUrl + "/api/v1/webhooks", e.Payload, new Dictionary<string, string>
        {
            ["X-LedgerHub-Key-Id"] = c.KeyId, ["X-LedgerHub-Key"] = c.ApiKey, ["X-LedgerHub-Signature"] = signature
        });
        if (status is < 200 or > 299) throw new HttpRequestException($"LedgerHub webhook {status}");
        c.LastDeliveryAt = DateTime.UtcNow;
        c.LastDeliveryNote = status == 200 ? "duplicate (already delivered)" : $"{status} Accepted";
    }
}
