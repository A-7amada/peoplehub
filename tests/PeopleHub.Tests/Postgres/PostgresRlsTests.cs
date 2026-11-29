using Microsoft.EntityFrameworkCore;
using Npgsql;
using PeopleHub.Infrastructure.Persistence;
using Xunit;
namespace PeopleHub.Tests.Postgres;

/// <summary>Runs only when TEST_POSTGRES points to a disposable server (CI service container). Applies docs/architecture/rls/postgres-rls.sql to a scratch
/// database made from the real migrations and proves two fictional companies cannot see or write each other's rows as a non-owner role.
/// This does not touch production and does not wire app.tenant_id into the app.</summary>
public class PostgresRlsTests
{
    static string Script()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "docs", "architecture", "rls", "postgres-rls.sql"))) d = d.Parent;
        return File.ReadAllText(Path.Combine(d!.FullName, "docs", "architecture", "rls", "postgres-rls.sql"));
    }
    [PostgresFact]
    public async Task RlsIsolatesTwoCompaniesForANonOwnerRole()
    {
        var connection = Environment.GetEnvironmentVariable("TEST_POSTGRES"); if (connection == null) return;
        var name = "ph_rls_" + Guid.NewGuid().ToString("N")[..12]; var role = name + "_app";
        await using (var admin = new NpgsqlConnection(connection)) { await admin.OpenAsync(); await using var c = new NpgsqlCommand($"CREATE DATABASE {name}", admin); await c.ExecuteNonQueryAsync(); }
        try
        {
            var cs = new NpgsqlConnectionStringBuilder(connection) { Database = name };
            await using (var mdb = new PgDbContext(new DbContextOptionsBuilder<PgDbContext>().UseNpgsql(cs.ConnectionString).Options)) await mdb.Database.MigrateAsync();
            async Task Exec(NpgsqlConnection con, string sql) { await using var cmd = new NpgsqlCommand(sql, con); await cmd.ExecuteNonQueryAsync(); }
            async Task<long> Count(NpgsqlConnection con, string sql) { await using var cmd = new NpgsqlCommand(sql, con); return Convert.ToInt64(await cmd.ExecuteScalarAsync()); }
            await using (var owner = new NpgsqlConnection(cs.ConnectionString))
            {
                await owner.OpenAsync();
                await Exec(owner, Script());
                await Exec(owner, $"CREATE ROLE {role} LOGIN PASSWORD 'rls-test-only' NOSUPERUSER NOBYPASSRLS");
                await Exec(owner, $"GRANT USAGE ON SCHEMA public TO {role}; GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO {role}; GRANT USAGE ON ALL SEQUENCES IN SCHEMA public TO {role}");
            }
            var appCs = new NpgsqlConnectionStringBuilder(cs.ConnectionString) { Username = role, Password = "rls-test-only", Pooling = false }.ConnectionString;
            async Task Insert(NpgsqlConnection con, int tenant, string key) =>
                await Exec(con, $"SELECT set_config('app.tenant_id','{tenant}',false); INSERT INTO \"AppSetting\" (\"Key\",\"Value\",\"TenantId\",\"Revision\") VALUES ('{key}','v',{tenant},'')");
            await using var a = new NpgsqlConnection(appCs); await a.OpenAsync();
            await Insert(a, 9001, "rls-key-a");
            await Exec(a, "SELECT set_config('app.tenant_id','9002',false)");
            await Insert(a, 9002, "rls-key-b");
            Assert.Equal(1, await Count(a, "SELECT count(*) FROM \"AppSetting\""));           // tenant 9002 sees only its own row
            Assert.Equal(0, await Count(a, "SELECT count(*) FROM \"AppSetting\" WHERE \"Key\"='rls-key-a'"));
            await Exec(a, "UPDATE \"AppSetting\" SET \"Value\"='x' WHERE \"Key\"='rls-key-a'");   // updates 0 rows
            await Assert.ThrowsAnyAsync<PostgresException>(() => Exec(a, "INSERT INTO \"AppSetting\" (\"Key\",\"Value\",\"TenantId\",\"Revision\") VALUES ('cross','v',9001,'')"));
            await Exec(a, "SELECT set_config('app.tenant_id','',false)");
            Assert.Equal(0, await Count(a, "SELECT count(*) FROM \"AppSetting\""));            // no tenant set: nothing visible
            await Exec(a, "SELECT set_config('app.tenant_id','9001',false)");
            Assert.Equal(1, await Count(a, "SELECT count(*) FROM \"AppSetting\" WHERE \"Key\"='rls-key-a' AND \"Value\"='v'")); // untouched by 9002
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var admin = new NpgsqlConnection(connection); await admin.OpenAsync();
            await using (var d = new NpgsqlCommand($"DROP DATABASE {name} WITH (FORCE)", admin)) await d.ExecuteNonQueryAsync();
            await using (var r = new NpgsqlCommand($"DROP ROLE IF EXISTS {role}", admin)) await r.ExecuteNonQueryAsync();
        }
    }
}
