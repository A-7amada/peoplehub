using System.Data.Common;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
namespace PeopleHub.Infrastructure.Persistence;

/// <summary>NEW-02 / ADR-0023 stage 5. Tells PostgreSQL which company a connection is working for, so row-level security can refuse other companies' rows.
/// Before a command runs, it sets <c>app.tenant_id</c> (the company) and <c>app.bypass</c> ("on" only for platform staff and platform jobs) when they differ from what the connection already has.
/// Outside a transaction the setting is session level; inside a transaction it is transaction local, so a rollback can never leave a wrong value behind.
/// The setting is forgotten when the connection is opened or closed (returned to the pool). Off unless RLS_TENANT_CONTEXT=on. Needs a direct (non-pooler) connection. No tenant means no rows (fail closed).</summary>
public sealed class TenantSessionInterceptor(ILogger<TenantSessionInterceptor>? log = null) : DbCommandInterceptor
{
    sealed class State { public string? Session; public object? Tx; public string? TxValue; }
    readonly ConditionalWeakTable<DbConnection, State> states = new();
    static long bypassUses;
    /// <summary>How many times a connection was switched into the platform bypass since start (surfaced for audit and tests).</summary>
    public static long BypassUses => Interlocked.Read(ref bypassUses);

    public static bool IsPooler(string? connectionString) => (connectionString ?? "").Contains("-pooler", StringComparison.OrdinalIgnoreCase) || (connectionString ?? "").Contains("pgbouncer", StringComparison.OrdinalIgnoreCase);

    static (string Tenant, string Bypass) Desired(AppDbContext? c) => c == null ? ("", "off") : c.IsPlatformScope ? ("", "on") : (c.EffectiveTenantId.ToString(), "off");

    void Apply(DbCommand cmd, AppDbContext? ctx, bool async, CancellationToken ct, out Task? pending)
    {
        pending = null;
        if (cmd.CommandText.StartsWith("SELECT set_config('app.", StringComparison.Ordinal)) return;
        var (t, b) = Desired(ctx); var key = t + "|" + b; var st = states.GetOrCreateValue(cmd.Connection!);
        var inTx = cmd.Transaction != null;
        if (inTx ? (ReferenceEquals(st.Tx, cmd.Transaction) && st.TxValue == key) : st.Session == key) return;
        using var set = cmd.Connection!.CreateCommand(); set.Transaction = cmd.Transaction;
        set.CommandText = $"SELECT set_config('app.tenant_id', @t, {(inTx ? "true" : "false")}), set_config('app.bypass', @b, {(inTx ? "true" : "false")})";
        var p1 = set.CreateParameter(); p1.ParameterName = "t"; p1.Value = t; set.Parameters.Add(p1);
        var p2 = set.CreateParameter(); p2.ParameterName = "b"; p2.Value = b; set.Parameters.Add(p2);
        set.ExecuteNonQuery();
        if (inTx) { st.Tx = cmd.Transaction; st.TxValue = key; } else st.Session = key;
        if (b == "on") { Interlocked.Increment(ref bypassUses); log?.LogWarning("RLS bypass enabled on a connection for a platform-scope operation"); }
    }
    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData e, InterceptionResult<DbDataReader> r) { Apply(command, e.Context as AppDbContext, false, default, out _); return r; }
    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData e, InterceptionResult<DbDataReader> r, CancellationToken ct = default) { Apply(command, e.Context as AppDbContext, true, ct, out _); return new(r); }
    public override InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData e, InterceptionResult<int> r) { Apply(command, e.Context as AppDbContext, false, default, out _); return r; }
    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData e, InterceptionResult<int> r, CancellationToken ct = default) { Apply(command, e.Context as AppDbContext, true, ct, out _); return new(r); }
    public override InterceptionResult<object> ScalarExecuting(DbCommand command, CommandEventData e, InterceptionResult<object> r) { Apply(command, e.Context as AppDbContext, false, default, out _); return r; }
    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command, CommandEventData e, InterceptionResult<object> r, CancellationToken ct = default) { Apply(command, e.Context as AppDbContext, true, ct, out _); return new(r); }

    /// <summary>Call from a DbConnectionInterceptor on open/close; kept public so tests can forget a connection.</summary>
    public void Forget(DbConnection c) { if (states.TryGetValue(c, out var s)) { s.Session = null; s.Tx = null; s.TxValue = null; } }
}

/// <summary>Resets the remembered setting when a connection is opened or returned to the pool.</summary>
public sealed class TenantSessionConnectionInterceptor(TenantSessionInterceptor owner) : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection c, ConnectionEndEventData e) => owner.Forget(c);
    public override Task ConnectionOpenedAsync(DbConnection c, ConnectionEndEventData e, CancellationToken ct = default) { owner.Forget(c); return Task.CompletedTask; }
    public override InterceptionResult ConnectionClosing(DbConnection c, ConnectionEventData e, InterceptionResult r) { owner.Forget(c); return r; }
    public override ValueTask<InterceptionResult> ConnectionClosingAsync(DbConnection c, ConnectionEventData e, InterceptionResult r) { owner.Forget(c); return new(r); }
}
