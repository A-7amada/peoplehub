using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PeopleHub.Application.Common;
using PeopleHub.Application.Common.Tenancy;
using PeopleHub.Application.Modules.Operations;
using PeopleHub.Domain.Entities;
using PeopleHub.Infrastructure.Persistence;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>US-D2-001..007 / TC-D2-001..009: the PeopleHub side of the LedgerHub contract. SQLite only; HTTP is a stub handler.</summary>
public class LedgerHubTests
{
    class User(params string[] grants) : ICurrentUser
    {
        public string Email => "ledger@example.local"; public int? EmployeeId => null; public int UserId => 1;
        public bool IsAuthenticated => true; public bool IsInRole(string r) => false; public bool Can(string p) => grants.Contains(p);
    }
    class TenantCtx(int id) : ITenantContext { public int TenantId => id; public bool IsPlatform => false; }
    record Captured(string Url, string Body, IReadOnlyDictionary<string, string>? Headers);
    class StubHttp(Func<Captured, HttpStatusCode> respond) : ILedgerHttp
    {
        public List<Captured> Calls = new();
        public Task<(int Status, string Body)> PostJsonAsync(string url, string json) => PostJsonAsync(url, json, null);
        public Task<(int Status, string Body)> PostJsonAsync(string url, string json, IReadOnlyDictionary<string, string>? headers)
        {
            var c = new Captured(url, json, headers);
            Calls.Add(c);
            var code = respond(c);
            return Task.FromResult(((int)code, code == HttpStatusCode.OK ? "{\"duplicate\":true}" : "{}"));
        }
    }
    static async Task<AppDbContext> Open(int tenant = 1)
    {
        var d = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options, new TenantCtx(tenant));
        await d.Database.OpenConnectionAsync(); await d.Database.EnsureCreatedAsync(); return d;
    }
    static LedgerHubService SvcFor(AppDbContext d, StubHttp http, int tenant, ICurrentUser? u = null)
    {
        var c = new AppClock(TimeProvider.System); var me = u ?? new User(Perm.AdmSettings);
        return new LedgerHubService(d, me, new AuditService(d, me, c), c, http, new IntegrationOutbox(d, c, []), new TenantCtx(tenant));
    }
    static async Task SeedConnection(AppDbContext d, string baseUrl = "https://ledgerhub.example.test", string keyId = "kid1", string apiKey = "apikey1", string secret = "secret1", string status = "Enabled")
    {
        d.Add(new LedgerHubConnection { BaseUrl = baseUrl, CompanyId = "co1", KeyId = keyId, ApiKey = apiKey, SigningSecret = secret, Status = status, PairedAt = DateTime.UtcNow, PairedBy = "t" });
        await d.SaveChangesAsync();
    }
    static async Task SeedAllMappings(AppDbContext d)
    {
        foreach (var c in LedgerComponents.Names) d.Add(new LedgerAccountMapping { Component = c, AccountCode = "9999", Actor = "t", At = DateTime.UtcNow });
        await d.SaveChangesAsync();
    }
    static async Task SeedRunWithLines(AppDbContext d, List<PayrollLine> lines)
    {
        var dept = new Department { Name = "Fictional", CostCenter = "CC1" }; var branch = new Branch { Name = "F" }; var title = new JobTitle { Name = "F" };
        d.Add(dept); d.Add(branch); d.Add(title); await d.SaveChangesAsync();
        foreach (var id in lines.Select(x => x.EmployeeId).Distinct())
            d.Add(new Employee { Id = id, Code = "E" + id, FullName = "Fictional " + id, FullNameAr = "خيالي", DepartmentId = dept.Id, BranchId = branch.Id, JobTitleId = title.Id, HireDate = new DateTime(2026, 1, 1), BasicSalary = 8000m });
        d.Add(new PayrollRun { Id = 1, Year = 2026, Month = 12, Status = PayrollStatus.Finalized, CalculationVersion = 1, CreatedBy = "x" });
        foreach (var l in lines) d.Add(l);
        await d.SaveChangesAsync();
    }
    static List<PayrollLine> SampleLines(decimal basic = 8000m, decimal ins = 880m, decimal tax = 200m, decimal adv = 0m) =>
    [
        new PayrollLine
        {
            RunId = 1, EmployeeId = 6, EmployeeCodeSnapshot = "E6", EmployeeNameSnapshot = "Fictional A", CostCenterSnapshot = "CC1",
            Basic = basic, Allowances = 0, Overtime = 0, Bonus = 0, Insurance = ins, Tax = tax, Martyrs = 0, AdvanceInstallment = adv,
            Gross = basic, TotalDeductions = ins + tax + adv, Net = basic - ins - tax - adv
        }
    ];

    [Fact] public async Task SignatureMatchesContractAndTamperFails_TC_D2_001()
    {
        await using var d = await Open(); var http = new StubHttp(_ => HttpStatusCode.Accepted);
        await SeedConnection(d, secret: "s3cret");
        var payload = "{\"id\":\"e1\",\"type\":\"employee.upsert\",\"data\":{}}";
        var sender = new LedgerHubSender("employee.upsert", d, http);
        await sender.HandleAsync(new IntegrationEvent { EventType = "employee.upsert", Payload = payload });
        var call = Assert.Single(http.Calls);
        Assert.Equal("kid1", call.Headers!["X-LedgerHub-Key-Id"]); Assert.Equal("apikey1", call.Headers["X-LedgerHub-Key"]);
        var expect = Convert.ToHexString(System.Security.Cryptography.HMACSHA256.HashData(Encoding.UTF8.GetBytes("s3cret"), Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
        Assert.Equal(expect, call.Headers["X-LedgerHub-Signature"]);
        var tampered = Convert.ToHexString(System.Security.Cryptography.HMACSHA256.HashData(Encoding.UTF8.GetBytes("s3cret"), Encoding.UTF8.GetBytes(payload + " "))).ToLowerInvariant();
        Assert.NotEqual(tampered, call.Headers["X-LedgerHub-Signature"]); // LedgerHub recomputes over the raw body: any change mismatches
    }

    [Fact] public async Task PayrollPostingIsIdempotentPerRunAndVersion_TC_D2_002()
    {
        await using var d = await Open(); var http = new StubHttp(_ => HttpStatusCode.Accepted);
        await SeedConnection(d); await SeedAllMappings(d);
        var run = new PayrollRun { Id = 1, Year = 2026, Month = 12, Status = PayrollStatus.Finalized, CalculationVersion = 1, CreatedBy = "x" };
        var svc = SvcFor(d, http, 1);
        await svc.PostPayrollRunAsync(run, true, "t");
        await svc.PostPayrollRunAsync(run, true, "t"); // replay: same key, no second event
        Assert.Equal(1, await d.Set<IntegrationEvent>().CountAsync());
        Assert.Equal("Queued", (await d.Set<LedgerPayrollPosting>().SingleAsync()).Status);
    }

    [Fact] public void PayrollJournalIsBalancedAndTotalsReconcile_TC_D2_003_009()
    {
        var lines = new List<PayrollLine>
        {
            new() { RunId = 1, EmployeeId = 6, CostCenterSnapshot = "CC1", Basic = 8000m, Allowances = 500m, Bonus = 200m, Overtime = 100m, Insurance = 880m, Tax = 200m, Martyrs = 4.5m, Gross = 8800m, TotalDeductions = 1084.5m, Net = 7715.5m },
            new() { RunId = 1, EmployeeId = 7, CostCenterSnapshot = "", Basic = 5000m, AbsenceDeduction = 166.67m, Insurance = 550m, Tax = 0, Gross = 5000m, TotalDeductions = 716.67m, Net = 4283.33m }
        };
        var json = LedgerHubPayloads.BuildPayrollPosted("k1", "run-2026-12", "2026-12", 1, "EGP", lines, EgyptPack.Y2026, out var debit, out var net);
        using var doc = JsonDocument.Parse(json);
        var data = doc.RootElement.GetProperty("data");
        Assert.Equal("run-2026-12", data.GetProperty("runId").GetString());
        Assert.Equal("2026-12", data.GetProperty("period").GetString());
        Assert.Equal(1, data.GetProperty("calcVersion").GetInt32());
        var jl = data.GetProperty("lines").EnumerateArray().ToList();
        decimal Sum(string side) => jl.Where(x => LedgerComponents.Names.Contains(x.GetProperty("component").GetString()) &&
            (side == "D" ? LedgerComponents.Debits : LedgerComponents.Credits).Contains(x.GetProperty("component").GetString()!)).Sum(x => x.GetProperty("amount").GetDecimal());
        Assert.Equal(Sum("D"), Sum("C"));
        Assert.Equal(Sum("D"), debit);
        Assert.Equal(7715.5m + 4283.33m, net);
        // non-contract deductions reduce the basic expense line (documented model): 8000 + (5000-166.67)
        Assert.Contains(jl, x => x.GetProperty("component").GetString() == "basic" && x.GetProperty("amount").GetDecimal() == 8000m && x.GetProperty("costCentreCode").GetString() == "CC1");
        Assert.Contains(jl, x => x.GetProperty("component").GetString() == "basic" && x.GetProperty("amount").GetDecimal() == 4833.33m);
        Assert.Contains(jl, x => x.GetProperty("component").GetString() == "tax" && x.GetProperty("amount").GetDecimal() == 204.5m);
        Assert.Contains(jl, x => x.GetProperty("component").GetString() == "employerInsurance" && x.GetProperty("amount").GetDecimal() == (8000m + 500m + 5000m) * 0.1875m);
    }

    [Fact] public async Task MissingMappingBlocksPostingWithClearError_TC_D2_004()
    {
        await using var d = await Open(); var http = new StubHttp(_ => HttpStatusCode.Accepted);
        await SeedConnection(d);
        await SeedRunWithLines(d, SampleLines());
        var run = await d.Set<PayrollRun>().SingleAsync();
        var svc = SvcFor(d, http, 1);
        var ex = await Assert.ThrowsAsync<DomainException>(() => svc.PostPayrollRunAsync(run, true, "t"));
        Assert.Equal("err.ledgerMapping", ex.Message);
        var p = await d.Set<LedgerPayrollPosting>().SingleAsync();
        Assert.Equal("MappingMissing", p.Status); Assert.Contains("basic", p.Detail); Assert.Contains("tax", p.Detail);
        Assert.Equal(0, await d.Set<IntegrationEvent>().CountAsync());
        // payroll finalization is never blocked (US-D2-007): the non-throwing path just records the state
        var p2 = await svc.PostPayrollRunAsync(run, false, "system");
        Assert.Equal("MappingMissing", p2.Status);
    }

    [Fact] public async Task CorrectionEnqueuesNewVersionKey_TC_D2_005()
    {
        await using var d = await Open(); var http = new StubHttp(_ => HttpStatusCode.Accepted);
        await SeedConnection(d); await SeedAllMappings(d);
        await SeedRunWithLines(d, SampleLines());
        var svc = SvcFor(d, http, 1);
        await svc.PostPayrollRunAsync(await d.Set<PayrollRun>().SingleAsync(), true, "t");
        var run2 = await d.Set<PayrollRun>().SingleAsync(); run2.CalculationVersion = 2;
        await svc.PostPayrollRunAsync(run2, true, "t");
        var events = await d.Set<IntegrationEvent>().OrderBy(x => x.Id).ToListAsync();
        Assert.Equal(2, events.Count);
        Assert.Contains("v1", events[0].IdempotencyKey); Assert.Contains("v2", events[1].IdempotencyKey);
        using var doc = JsonDocument.Parse(events[1].Payload);
        Assert.Equal(2, doc.RootElement.GetProperty("data").GetProperty("calcVersion").GetInt32()); // LedgerHub reverses v1 on receipt
    }

    [Fact] public async Task FiveFailuresDeadLetter_TC_D2_006()
    {
        await using var d = await Open(); var http = new StubHttp(_ => HttpStatusCode.ServiceUnavailable);
        await SeedConnection(d);
        var t = new FakeTimeProvider(new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero));
        var outbox = new IntegrationOutbox(d, new AppClock(t), [new LedgerHubSender("employee.upsert", d, http)]);
        await outbox.EnqueueAsync("employee.upsert", 1, "k1", "{\"id\":\"e1\",\"type\":\"employee.upsert\",\"data\":{}}");
        await d.SaveChangesAsync();
        for (var i = 0; i < IntegrationOutbox.MaxAttempts; i++) { await outbox.ProcessDueAsync(); t.Advance(TimeSpan.FromHours(1)); }
        var e = await d.Set<IntegrationEvent>().SingleAsync();
        Assert.Equal("DeadLetter", e.Status); Assert.Equal(IntegrationOutbox.MaxAttempts, e.Attempts);
        Assert.Equal(nameof(HttpRequestException), e.LastError); // type only, never a payload echo
    }

    [Fact] public async Task TenantEventsUseOnlyTheirOwnConnection_TC_D2_007()
    {
        // One shared in-memory database, two tenant scopes: a tenant's scope can only ever load its own connection, so its events only go to its own endpoint.
        var name = "ledgerhub-" + Guid.NewGuid().ToString("N");
        AppDbContext Mk(int t)
        {
            var d = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={name};Mode=Memory;Cache=Shared").Options, new TenantCtx(t));
            d.Database.OpenConnection(); return d;
        }
        await using var keeper = Mk(1); await keeper.Database.EnsureCreatedAsync();
        await using var da = Mk(1); await SeedConnection(da, baseUrl: "https://a.example.test", keyId: "kidA", apiKey: "keyA", secret: "secA");
        await using var db2 = Mk(2); await SeedConnection(db2, baseUrl: "https://b.example.test", keyId: "kidB", apiKey: "keyB", secret: "secB");
        Assert.Equal("kidA", (await da.Set<LedgerHubConnection>().SingleAsync()).KeyId);   // tenant 1 sees only its own
        Assert.Equal("kidB", (await db2.Set<LedgerHubConnection>().SingleAsync()).KeyId);   // tenant 2 sees only its own
        Assert.Equal(2, await da.Set<LedgerHubConnection>().IgnoreQueryFilters().CountAsync());
        // and an event enqueued in tenant 1 is invisible in tenant 2's outbox scope
        var http = new StubHttp(_ => HttpStatusCode.Accepted);
        var outbox1 = new IntegrationOutbox(da, new AppClock(TimeProvider.System), [new LedgerHubSender("employee.upsert", da, http)]);
        await outbox1.EnqueueAsync("employee.upsert", 1, "k-tenant-1", "{\"id\":\"e1\",\"type\":\"employee.upsert\",\"data\":{}}");
        await da.SaveChangesAsync();
        Assert.Empty(await db2.Set<IntegrationEvent>().ToListAsync());
        Assert.Equal(1, await outbox1.ProcessDueAsync());
        Assert.Equal("https://a.example.test/api/v1/webhooks", http.Calls.Single().Url);
    }

    [Fact] public async Task SenderSuccessRecordsAck_TC_D2_003_ack()
    {
        await using var d = await Open(); var http = new StubHttp(_ => HttpStatusCode.Accepted);
        await SeedConnection(d);
        var outbox = new IntegrationOutbox(d, new AppClock(TimeProvider.System), [new LedgerHubSender("employee.upsert", d, http)]);
        await outbox.EnqueueAsync("employee.upsert", 1, "k1", "{\"id\":\"e1\",\"type\":\"employee.upsert\",\"data\":{}}");
        await d.SaveChangesAsync();
        Assert.Equal(1, await outbox.ProcessDueAsync());
        Assert.Equal("Done", (await d.Set<IntegrationEvent>().SingleAsync()).Status);
        Assert.Equal("202 Accepted", (await d.Set<LedgerHubConnection>().SingleAsync()).LastDeliveryNote);
    }

    [Fact] public async Task EmployeeUpsertPayloadMatchesContract_TC_D2_contract()
    {
        var e = new Employee { Id = 6, Code = "E6", FullName = "Ahmed Fictional", FullNameAr = "احمد", HireDate = new DateTime(2026, 1, 15), BasicSalary = 8000m };
        var json = LedgerHubPayloads.BuildEmployeeUpsert("evt-1", "ph1-6", e, "CC1");
        using var doc = JsonDocument.Parse(json);
        Assert.Equal("employee.upsert", doc.RootElement.GetProperty("type").GetString());
        var data = doc.RootElement.GetProperty("data");
        foreach (var f in new[] { "externalId", "code", "nameAr", "nameEn", "hireDate", "basicSalary", "costCentreCode" }) Assert.True(data.TryGetProperty(f, out _), f);
        Assert.Equal("2026-01-15", data.GetProperty("hireDate").GetString());
        Assert.Equal(8000m, data.GetProperty("basicSalary").GetDecimal());
    }

    [Fact] public async Task SyncEnqueueSkippedWhenLinkDisabled()
    {
        await using var d = await Open(); var http = new StubHttp(_ => HttpStatusCode.Accepted);
        var svc = SvcFor(d, http, 1);
        Assert.False(await svc.EnqueueEmployeeTerminateAsync(6, new DateTime(2026, 12, 1))); // no connection at all
        await SeedConnection(d, status: "Disabled");
        Assert.False(await svc.EnqueueEmployeeTerminateAsync(6, new DateTime(2026, 12, 1)));
        Assert.Equal(0, await d.Set<IntegrationEvent>().CountAsync());
    }
}
