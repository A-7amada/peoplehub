using Xunit;
namespace PeopleHub.Tests;

/// <summary>NEW-10 production fix (TC-NEW-10-8): EF Core 10 runs CREATE TABLE IF NOT EXISTS on the migrations history table inside MigrateAsync, which the non-owner app role (ph_app_rls, no CREATE on schema public) cannot do. Startup therefore calls MigrateAsync only when a migration is pending. Source-level guard; the behaviour is proven by the non-owner rehearsal recorded in docs/NET10-UPGRADE.md.</summary>
public class StartupMigrationGuardTests
{
 static string? Find(string rel) { var d = new DirectoryInfo(AppContext.BaseDirectory); while (d != null && !File.Exists(Path.Combine(d.FullName, rel))) d = d.Parent; return d == null ? null : Path.Combine(d.FullName, rel); }
 [Fact] public void StartupMigratesOnlyWhenAMigrationIsPending()
 {
  var p = Find("src/PeopleHub.Web/Program.cs"); Assert.NotNull(p); var t = File.ReadAllText(p!);
  var g = t.IndexOf("GetPendingMigrationsAsync", StringComparison.Ordinal); var m = t.IndexOf("Database.MigrateAsync()", StringComparison.Ordinal);
  Assert.True(g > 0 && m > g, "MigrateAsync must be guarded by GetPendingMigrationsAsync");
 }
}
