using Microsoft.EntityFrameworkCore;
using Npgsql;
using PeopleHub.Application.Common.Tenancy;
using PeopleHub.Domain.Entities;
using PeopleHub.Infrastructure.Persistence;
using Xunit;
namespace PeopleHub.Tests.Postgres;

/// <summary>NEW-02 (TC-NEW-02-1..4): the app sets app.tenant_id per connection and the database refuses other companies' rows. Runs only when TEST_POSTGRES points to a disposable server.
/// Uses the real migrations, the real postgres-rls.sql and a non-owner NOBYPASSRLS role, and reads with raw SQL so the application's own query filter cannot hide a leak.</summary>
public class PostgresTenantSessionTests
{
    static string Script()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "docs", "architecture", "rls", "postgres-rls.sql"))) d = d.Parent;
        return File.ReadAllText(Path.Combine(d!.FullName, "docs", "architecture", "rls", "postgres-rls.sql"));
    }
    [PostgresFact]
    public async Task TenantContextIsSetPerConnectionDoesNotLeakThroughThePoolAndPlatformBypassIsCounted()
    {
        var connection = Environment.GetEnvironmentVariable("TEST_POSTGRES"); if (connection == null) return;
        var name = "ph_tsi_" + Guid.NewGuid().ToString("N")[..12]; var role = name + "_app";
        await using (var admin = new NpgsqlConnection(connection)) { await admin.OpenAsync(); await using var c = new NpgsqlCommand($"CREATE DATABASE {name}", admin); await c.ExecuteNonQueryAsync(); }
        try
        {
            var cs = new NpgsqlConnectionStringBuilder(connection) { Database = name };
            await using (var mdb = new PgDbContext(new DbContextOptionsBuilder<PgDbContext>().UseNpgsql(cs.ConnectionString).Options)) await mdb.Database.MigrateAsync();
            await using (var owner = new NpgsqlConnection(cs.ConnectionString))
            {
                await owner.OpenAsync();
                foreach (var sql in new[] { Script(), $"CREATE ROLE {role} LOGIN PASSWORD 'rls-test-only' NOSUPERUSER NOBYPASSRLS",
                    $"GRANT USAGE ON SCHEMA public TO {role}; GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO {role}; GRANT USAGE ON ALL SEQUENCES IN SCHEMA public TO {role}" })
                { await using var cmd = new NpgsqlCommand(sql, owner); await cmd.ExecuteNonQueryAsync(); }
            }
            var appCs = new NpgsqlConnectionStringBuilder(cs.ConnectionString) { Username = role, Password = "rls-test-only", Pooling = true, MaxPoolSize = 1, MinPoolSize = 0 }.ConnectionString;
            var tsi = new TenantSessionInterceptor();
            PgDbContext Ctx(int tenant, bool platform = false) => new(new DbContextOptionsBuilder<PgDbContext>().UseNpgsql(appCs).AddInterceptors(tsi, new TenantSessionConnectionInterceptor(tsi)).Options, new FixedTenantContext(tenant, platform));
            static Task<long> Count(PgDbContext c) => c.Database.SqlQueryRaw<long>("SELECT count(*)::bigint AS \"Value\" FROM \"AppSetting\"").SingleAsync();

            await using (var a = Ctx(9001)) { a.Add(new AppSetting { Key = "k-a", Value = "1" }); await a.SaveChangesAsync(); }
            await using (var b = Ctx(9002)) { b.Add(new AppSetting { Key = "k-b", Value = "1" }); await b.SaveChangesAsync(); }
            // TC-NEW-02-1/2: one pooled connection serves two companies in turn, each sees only its own row at the database level.
            await using (var a = Ctx(9001)) Assert.Equal(1, await Count(a));
            await using (var b = Ctx(9002)) Assert.Equal(1, await Count(b));
            await using (var a = Ctx(9001)) Assert.Equal(1, await Count(a));
            // transaction local: a rolled-back transaction leaves no wrong value behind
            await using (var b = Ctx(9002))
            {
                await using var tx = await b.Database.BeginTransactionAsync(); Assert.Equal(1, await Count(b)); await tx.RollbackAsync();
                Assert.Equal(1, await Count(b));
            }
            // TC-NEW-02-3: a context for a company that has no rows sees nothing (fail closed), and a raw pooled connection carries no tenant.
            await using (var none = Ctx(9999)) Assert.Equal(0, await Count(none));
            await using (var raw = new NpgsqlConnection(appCs)) { await raw.OpenAsync(); await using var cmd = new NpgsqlCommand("SELECT count(*) FROM \"AppSetting\"", raw); Assert.Equal(0L, Convert.ToInt64(await cmd.ExecuteScalarAsync())); }
            // TC-NEW-02-4: platform scope uses the explicit bypass, sees both companies, and the use is counted.
            var before = TenantSessionInterceptor.BypassUses;
            await using (var p = Ctx(TenantIds.Default, true)) Assert.Equal(2, await Count(p));
            Assert.True(TenantSessionInterceptor.BypassUses > before);
            await using (var a = Ctx(9001)) Assert.Equal(1, await Count(a));   // bypass did not stick to the pooled connection
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var admin = new NpgsqlConnection(connection); await admin.OpenAsync();
            await using (var d = new NpgsqlCommand($"DROP DATABASE {name} WITH (FORCE)", admin)) await d.ExecuteNonQueryAsync();
            await using (var r = new NpgsqlCommand($"DROP ROLE IF EXISTS {role}", admin)) await r.ExecuteNonQueryAsync();
        }
    }
    [Fact] public void PoolerEndpointsAreRecognisedSoTheFlagIsRefused()
    {
        Assert.True(TenantSessionInterceptor.IsPooler("Host=ep-x-pooler.eu-central-1.aws.neon.tech;Database=d"));
        Assert.False(TenantSessionInterceptor.IsPooler("Host=ep-x.eu-central-1.aws.neon.tech;Database=d"));
    }
}
