using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Internal;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Design.Internal;
using Microsoft.Extensions.DependencyInjection;
using PeopleHub.Infrastructure.Persistence;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>The EF model built from code must equal the committed migration snapshot, for both providers. Guards entity configuration
/// refactors (a split of OnModelCreating must not change the schema) and forgotten migrations.</summary>
public class ModelSnapshotTests
{
    static void NoPendingChanges(DbContext db)
    {
        var snapshot = db.GetService<IMigrationsAssembly>().ModelSnapshot;
        Assert.NotNull(snapshot);
        var initializer = db.GetService<IModelRuntimeInitializer>();
        var snapshotModel = initializer.Initialize(snapshot!.Model);
        var differ = db.GetService<IMigrationsModelDiffer>();
        var ops = differ.GetDifferences(snapshotModel.GetRelationalModel(), db.GetService<IDesignTimeModel>().Model.GetRelationalModel());
        Assert.True(ops.Count == 0, "Model differs from snapshot: " + string.Join("; ", ops.Select(o => o.GetType().Name)));
    }
    [Fact] public void SqliteModelMatchesSnapshot() { using var db = new SqliteFactory().CreateDbContext([]); NoPendingChanges(db); }
    [Fact] public void PostgresModelMatchesSnapshot() { using var db = new PgFactory().CreateDbContext([]); NoPendingChanges(db); }
}
