using Inspecta.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Inspecta.Domain.Tests;

/// <summary>
/// Migration rule: the model and the migrations must match. Since EF Core 9, MigrateAsync throws at start-up when the model has
/// changes no migration covers, so the API would not start on the server. The other tests build the schema with EnsureCreated
/// on SQLite and never run the migrations, so this is the only test that sees it. When it fails: add a migration
/// (dotnet ef migrations add Name --project Inspecta.Infrastructure --startup-project Inspecta.Infrastructure --output-dir Data/Migrations).
/// </summary>
public sealed class PendingModelChangesGuardTests
{
    [Fact]
    public void ThePostgresModelHasNoChangesWithoutAMigration()
    {
        // The design-time context uses Npgsql, like production; building the model needs no database connection.
        using var context = new InspectaDesignTimeDbContextFactory().CreateDbContext([]);

        Assert.False(context.Database.HasPendingModelChanges(),
            "The model has changes that no migration covers; the API would fail to start in production. Add a migration.");
    }
}
