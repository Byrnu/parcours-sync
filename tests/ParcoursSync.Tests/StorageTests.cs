using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ParcoursSync.Core.Configuration;
using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Engine;
using ParcoursSync.Core.Security;
using ParcoursSync.Core.Storage;

namespace ParcoursSync.Tests;

/// <summary>Vérifie la persistance et la protection des valeurs sur les deux fournisseurs.</summary>
public sealed class StorageTests
{
    /// <summary>Vérifie l’identification du fournisseur malgré les alias de chaîne pris en charge.</summary>
    [Theory]
    [InlineData("Data Source=simulation.db", StorageProvider.Sqlite)]
    [InlineData("Data Source=serveur;Initial Catalog=simulation", StorageProvider.SqlServer)]
    [InlineData("Server=serveur;Integrated Security=true", StorageProvider.SqlServer)]
    public void Detect_ProviderAliases_ResolvesProvider(string connection, StorageProvider expected)
    {
        Assert.Equal(expected, StorageProviderFactory.Detect(connection));
    }

    /// <summary>Vérifie que le rejet d’une chaîne invalide protège la valeur d’origine.</summary>
    [Theory]
    [InlineData("invalide")]
    [InlineData("Mode=ReadOnly")]
    [InlineData("Integrated Security=true")]
    public void Detect_InvalidConnection_RejectsWithoutEchoingIt(string input)
    {
        var error = Assert.Throws<ArgumentException>(() => StorageProviderFactory.Detect(input));
        Assert.DoesNotContain(input + ";", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Vérifie les migrations SQLite et l’état conservé sous protection.</summary>
    [Fact]
    public async Task MigrateAndPersist_Sqlite_PreservesStateAndProtectsValues()
    {
        var cancellation = CancellationToken.None;
        var scratch = Environment.GetEnvironmentVariable("PARCOURS_SYNC_TEST_SCRATCH") ?? Path.GetTempPath();
        var directory = Path.Combine(scratch, $"sync-test-{Guid.NewGuid():N}");
        var connection = new SqliteConnectionStringBuilder { DataSource = Path.Combine(directory, "sync.db") };
        var factory = new StorageProviderFactory(connection.ConnectionString);
        try
        {
            await CheckStoreAsync(factory, cancellation);
        }
        finally
        {
            await using var context = factory.CreateContext();
            await context.Database.EnsureDeletedAsync(cancellation);
            Directory.Delete(directory);
        }
    }

    /// <summary>Vérifie les migrations SQL Server et l’état conservé sous protection.</summary>
    [SqlServerFact]
    [Trait("Category", "SqlServer")]
    public async Task MigrateAndPersist_SqlServer_PreservesStateAndProtectsValues()
    {
        var cancellation = CancellationToken.None;
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("PARCOURS_SYNC_TEST_SQLSERVER"))
        {
            InitialCatalog = $"SyncTest_{Guid.NewGuid():N}",
        };
        var factory = new StorageProviderFactory(connection.ConnectionString);
        try
        {
            await CheckStoreAsync(factory, cancellation);
        }
        finally
        {
            await using var context = factory.CreateContext();
            await context.Database.EnsureDeletedAsync(cancellation);
        }
    }

    /// <summary>Exerce le même contrat de persistance sur le fournisseur sélectionné.</summary>
    private static async Task CheckStoreAsync(StorageProviderFactory factory, CancellationToken cancellation)
    {
        await factory.MigrateAsync(cancellation);
        await factory.MigrateAsync(cancellation);
        await using var database = factory.CreateContext();
        Assert.Equal(2, (await database.Database.GetAppliedMigrationsAsync(cancellation)).Count());

        var secretProtector = new LocalSecretProtector(new EphemeralDataProtectionProvider());
        var projects = new ProjectStore(factory, secretProtector, TimeProvider.System);
        var store = new SyncStore(factory, secretProtector);
        var project = await SaveAndReadProjectAsync(projects, database, cancellation);
        await CheckRunsAsync(store, projects, project, database, cancellation);
        await CheckStateInvalidationAsync(store, projects, project, cancellation);
        Assert.True(await projects.DeleteAsync(project.Id, cancellation));
        Assert.Empty(await projects.ListAsync(cancellation));
        await database.GetService<IMigrator>().MigrateAsync(Migration.InitialDatabase, cancellation);
        Assert.Empty(await database.Database.GetAppliedMigrationsAsync(cancellation));
    }

    /// <summary>Vérifie le passage d’une définition entre le magasin et les modèles de l’application.</summary>
    private static async Task<Project> SaveAndReadProjectAsync(
        ProjectStore projects, SyncDbContext database, CancellationToken cancellation)
    {
        var input = new Project
        {
            Name = "simulation",
            Source = new SourceSettings { ConnectionString = "jeu-de-test" },
            Target = new TargetSettings { BaseUrl = "https://example.test", ApiKey = "valeur-fictive" },
            Sets =
            [
                new SyncSet
                {
                    Name = "sites",
                    Sql = "définition",
                    Request = new RequestTemplate { Path = "/api/v1/sites/{id}" },
                    StoreValues = true,
                },
            ],
        };

        var registered = await projects.SaveAsync(input, matchName: false, cancellation);

        await Assert.ThrowsAsync<ProjectDefinitionException>(
            () => projects.CreateAsync(input with { Name = "invalide", Target = new TargetSettings() }, cancellation));
        Assert.NotEqual(Guid.Empty, registered.Id);
        Assert.NotEqual(Guid.Empty, Assert.Single(registered.Sets).Id);
        Assert.Equal(input.Target.ApiKey, (await projects.GetAsync(registered.Id, cancellation))?.Target.ApiKey);
        Assert.Empty(ProjectStore.Export(registered).Target.ApiKey);
        await Assert.ThrowsAsync<ProjectNameTakenException>(() => projects.SaveAsync(input, matchName: false, cancellation));

        var edited = await projects.SaveAsync(input with
        {
            Source = input.Source with { ConnectionString = SecretReference.Mask },
            Target = input.Target with { ApiKey = SecretReference.Mask },
        }, matchName: true, cancellation);
        Assert.Equal(registered.Id, edited.Id);
        Assert.Equal(registered.Sets[0].Id, edited.Sets[0].Id);
        Assert.Equal(input.Source.ConnectionString, edited.Source.ConnectionString);

        await database.Database.OpenConnectionAsync(cancellation);
        await using var command = database.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT Definition FROM Projects";
        var stored = Assert.IsType<string>(await command.ExecuteScalarAsync(cancellation));
        Assert.DoesNotContain(input.Source.ConnectionString, stored, StringComparison.Ordinal);
        Assert.DoesNotContain(input.Target.ApiKey, stored, StringComparison.Ordinal);
        return registered;
    }

    /// <summary>Vérifie les réservations, la clôture et les requêtes d’historique.</summary>
    private static async Task CheckRunsAsync(
        SyncStore store, ProjectStore projects, Project project, SyncDbContext database, CancellationToken cancellation)
    {
        var at = new DateTimeOffset(2026, 11, 17, 12, 0, 0, TimeSpan.Zero);
        var run = new RunInfo(Guid.NewGuid(), project.Id, RunTrigger.Cli, RunStatus.Running, false, false, at,
            null, null, "test", "1.0");
        var set = new SetRunInfo(Guid.NewGuid(), run.Id, project.Sets[0].Id, "sites", 0, SetRunStatus.Running,
            new SyncCounters(), at, null, null);
        var fp = RowHasher.Compute(new RowSnapshot([new("id", "A")]));
        await store.StartRunAsync(run, cancellation);
        await Assert.ThrowsAsync<RunInProgressException>(() => store.StartRunAsync(run with { Id = Guid.NewGuid() }, cancellation));
        await Assert.ThrowsAsync<RunInProgressException>(() => projects.DeleteAsync(project.Id, cancellation));
        await Assert.ThrowsAsync<DbUpdateException>(() => store.StartRunAsync(
            run with { ProjectId = Guid.NewGuid(), Id = Guid.NewGuid() }, cancellation));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            store.FinishRunAsync(run.Id, RunStatus.Running, at, null, cancellation));
        await store.SaveSetRunAsync(set, cancellation);
        await store.AddLogAsync(new RunLog(run.Id, set.Id, at, "info", "Démarrage."), cancellation);

        await store.ApplyRowsAsync(run, set.SetId, set.Id, [
            new RowMutation("A", Seen: true, Synced: fp,
                Change: new RowChangeInfo("A", ChangeType.New, [], 201, After: "{\"nom\":\"exemple\"}")),
            new RowMutation("B", Seen: true, Synced: fp),
        ], at, cancellation);
        var state = await database.RowStates.SingleAsync(row => row.RowKey == "A", cancellation);
        state.RowKey = "simule-corruption";
        await database.SaveChangesAsync(cancellation);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.ApplyRowsAsync(
            run, set.SetId, set.Id, [new RowMutation("A", Seen: true)], at, cancellation));
        state.RowKey = "A";
        await database.SaveChangesAsync(cancellation);
        await store.SaveSetRunAsync(set with { Status = SetRunStatus.Succeeded, EndedAt = at }, cancellation);
        await store.SaveSetRunAsync(set with { Status = SetRunStatus.Failed, EndedAt = at }, cancellation);
        await store.FinishRunAsync(run.Id, RunStatus.Succeeded, at, null, cancellation);
        Assert.Equal(RunStatus.Succeeded, (await store.GetRunAsync(run.Id, cancellation))?.Status);
        Assert.Equal(SetRunStatus.Succeeded, Assert.Single(await store.ListSetsAsync(run.Id, cancellation)).Status);
        Assert.Equal(1, (await store.ListLogsAsync(run.Id, set.Id, "info", 1, 5, cancellation)).Total);
        var changes = await store.ListChangesAsync(run.Id, set.Id, ChangeType.New, "A", 1, 5, cancellation);
        Assert.NotNull(Assert.Single(changes.Items).After);
        Assert.True((await database.LogEntries.AsNoTracking().SingleAsync(cancellation)).Id > 0);
        Assert.True((await database.RowChanges.AsNoTracking().SingleAsync(cancellation)).Id > 0);
        var listed = await store.ListRunsAsync(run.ProjectId, RunStatus.Succeeded, at, at, 1, 5, cancellation);
        Assert.Equal(run.Id, Assert.Single(listed.Items).Id);

        var next = run with { Id = Guid.NewGuid(), StartedAt = at.AddDays(1) };
        await store.StartRunAsync(next, cancellation);
        var nextSet = set with { Id = Guid.NewGuid(), RunId = next.Id };
        await store.SaveSetRunAsync(nextSet, cancellation);
        var firstPage = Assert.Single(await store.ReadMissingAsync(project.Id, set.SetId, next.Id, null, 1, cancellation));
        var secondPage = Assert.Single(await store.ReadMissingAsync(project.Id, set.SetId, next.Id, firstPage.KeyHash, 1, cancellation));
        Assert.NotEqual(firstPage.Key, secondPage.Key);
        await store.ApplyRowsAsync(next, set.SetId, nextSet.Id, [
            new RowMutation("A", Seen: true, Change: new RowChangeInfo("A", ChangeType.Failed, [], 422)),
        ], next.StartedAt, cancellation);
        Assert.Equal("B", Assert.Single(await store.ReadMissingAsync(project.Id, set.SetId, next.Id, null, 5, cancellation)).Key);
        var states = await store.ReadRowsAsync(project.Id, set.SetId, ["A"], includeValues: false, cancellation);
        Assert.Equal(fp.RowHash, states["A"].Fingerprint.RowHash);
        Assert.Equal(next.Id, states["A"].LastSeenRunId);
        Assert.Equal(at, states["A"].SyncedAt);
        Assert.Equal(nameof(StoredRowState), states["A"].ToString());

        await store.ApplyRowsAsync(next with { IsDryRun = true }, set.SetId, nextSet.Id, [
            new RowMutation("A", DeleteState: true, Change: new RowChangeInfo("A", ChangeType.Removed, [])),
        ], next.StartedAt, cancellation);
        Assert.Single(await store.ReadRowsAsync(project.Id, set.SetId, ["A"], includeValues: true, cancellation));
        Assert.Equal(1, await store.PurgeAsync(next.StartedAt, cancellation));
        Assert.Null(await store.GetRunAsync(run.Id, cancellation));
        Assert.NotNull(await store.GetRunAsync(next.Id, cancellation));
        Assert.Single(await store.ReadRowsAsync(project.Id, set.SetId, ["A"], includeValues: false, cancellation));
        Assert.Null(await store.GetRetentionAsync(cancellation));
        await store.SetRetentionAsync(45, cancellation);
        await store.SetRetentionAsync(60, cancellation);
        Assert.Equal(60, await store.GetRetentionAsync(cancellation));
        await store.FinishRunAsync(next.Id, RunStatus.Succeeded, next.StartedAt, null, cancellation);
    }

    /// <summary>Vérifie les conditions qui invalident les empreintes et les valeurs enregistrées.</summary>
    private static async Task CheckStateInvalidationAsync(
        SyncStore store, ProjectStore projects, Project project, CancellationToken cancellation)
    {
        var set = Assert.Single(project.Sets);
        var unchanged = await projects.SaveAsync(project with { Sets = [set with { StoreValues = false }] }, false, cancellation);
        var retained = await store.ReadRowsAsync(project.Id, set.Id, ["A"], includeValues: true, cancellation);
        Assert.Null(Assert.Single(retained).Value.Values);

        var edited = await projects.SaveAsync(unchanged with
        {
            Sets = [unchanged.Sets[0] with { Request = set.Request with { Path = "/api/v1/locaux/{id}" } }],
        }, false, cancellation);
        Assert.Empty(await store.ReadRowsAsync(project.Id, set.Id, ["A"], includeValues: true, cancellation));
        var moved = await projects.SaveAsync(edited with { Target = edited.Target with { BaseUrl = "https://autre.example.test" } },
            false, cancellation);
        Assert.Equal(edited.Id, moved.Id);
    }
}
