using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Sources;
using ParcoursSync.Core.Storage;

namespace ParcoursSync.Tests;

/// <summary>Vérifie les types lus dans SQL Server et l’annulation de la transaction de lecture.</summary>
public sealed class SqlServerRowSourceTests
{
    /// <summary>Vérifie les types restitués et l’annulation des écritures à la fermeture de la transaction source.</summary>
    [SqlServerFact]
    [Trait("Category", "SqlServer")]
    public async Task ReadAsync_TypedResultAndAbandonedTransaction_LeavesSourceUnchanged()
    {
        var cancellation = CancellationToken.None;
        var credentials = Environment.GetEnvironmentVariable("PARCOURS_SYNC_TEST_SQLSERVER");
        var options = new SqlConnectionStringBuilder(credentials)
        {
            InitialCatalog = $"SourceTest_{Guid.NewGuid():N}",
        };
        var factory = new StorageProviderFactory(options.ConnectionString);
        try
        {
            await factory.MigrateAsync(cancellation);
            await CheckRollbackAsync(new SourceSettings { ConnectionString = options.ConnectionString }, cancellation);
            await CheckFailuresAsync(new SourceSettings { ConnectionString = options.ConnectionString }, cancellation);
        }
        finally
        {
            await using var database = factory.CreateContext();
            await database.Database.EnsureDeletedAsync(cancellation);
        }
    }

    /// <summary>Vérifie depuis une autre connexion que les opérations du lecteur ont été annulées.</summary>
    private static async Task CheckRollbackAsync(SourceSettings settings, CancellationToken cancellation)
    {
        await using var admin = new SqlConnection(settings.ConnectionString);
        await admin.OpenAsync(cancellation);
        await using var prepare = admin.CreateCommand();
        prepare.CommandText = """
            CREATE TABLE InputRows (Id int NOT NULL, Name nvarchar(50) NOT NULL);
            INSERT INTO InputRows VALUES (1, N'Avant');
            """;
        await prepare.ExecuteNonQueryAsync(cancellation);
        var source = new SqlServerRowSource();
        await source.TestConnectionAsync(settings, cancellation);

        var set = new SyncSet
        {
            Sql = """
                UPDATE InputRows SET Name = N'Après';
                SELECT Id AS id, Name AS name, CAST('2026-11-17' AS date) AS day,
                       CAST('12:34:00' AS time) AS hour, CAST(1.5 AS decimal(4,2)) AS amount
                FROM InputRows;
                """,
        };
        await using (var rows = await source.OpenAsync(settings, set, cancellation))
        {
            Assert.Equal(["id", "name", "day", "hour", "amount"], rows.Columns);
            var collected = new List<RowSnapshot>();
            await foreach (var row in rows.ReadAsync(cancellation))
            {
                collected.Add(row);
            }

            var item = Assert.Single(collected);
            Assert.Equal("1", item.Key.Value);
            Assert.Equal("Après", item.Columns[1].Value);
            Assert.Equal(new DateOnly(2026, 11, 17), item.Columns[2].Value);
            Assert.Equal(new TimeOnly(12, 34), item.Columns[3].Value);
            Assert.IsType<System.Data.SqlTypes.SqlDecimal>(item.Columns[4].Value);
        }

        await using var verify = admin.CreateCommand();
        verify.CommandText = "SELECT Name FROM InputRows";
        Assert.Equal("Avant", await verify.ExecuteScalarAsync(cancellation));
    }

    /// <summary>Exerce les erreurs de lecture et de résultats supplémentaires du fournisseur.</summary>
    private static async Task CheckFailuresAsync(SourceSettings settings, CancellationToken cancellation)
    {
        var source = new SqlServerRowSource();
        var bad = await Assert.ThrowsAsync<SourceQueryException>(() =>
            source.OpenAsync(settings, new SyncSet { Sql = "SELECT absente FROM InputRows" }, cancellation));
        Assert.Equal("source_query_failed", bad.Code);
        var key = await CollectFailureAsync(source, settings, "SELECT CAST(NULL AS int) AS id", cancellation);
        Assert.Equal("source_invalid_key", key);
        var extra = await CollectFailureAsync(source, settings, "SELECT 1 AS id; SELECT 2 AS id", cancellation);
        Assert.Equal("source_multiple_results", extra);
        var broken = await CollectFailureAsync(source, settings, "SELECT 1 AS id; RAISERROR ('Fictif', 16, 1)", cancellation);
        Assert.Equal("source_query_failed", broken);

        var invalidRow = await CollectFailureAsync(source, settings, "SELECT 1 AS id, 1 / Id AS name FROM (VALUES (1), (0)) AS A(Id)",
            cancellation);
        Assert.Equal("source_query_failed", invalidRow);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            source.TestConnectionAsync(settings, new CancellationToken(canceled: true)));
        using var cancelQuery = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => source.OpenAsync(settings, new SyncSet
        {
            Sql = "WAITFOR DELAY '00:00:05'; SELECT 1 AS id",
        }, cancelQuery.Token));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => source.OpenAsync(settings with { CommandTimeoutSeconds = -1 },
            new SyncSet { Sql = "SELECT 1 AS id" }, cancellation));
    }

    /// <summary>Capture l’échec produit pendant l’énumération de la source.</summary>
    private static async Task<string> CollectFailureAsync(
        SqlServerRowSource source, SourceSettings settings, string statement, CancellationToken cancellation)
    {
        var failure = await Assert.ThrowsAsync<SourceQueryException>(async () =>
        {
            await using var reader = await source.OpenAsync(settings, new SyncSet { Sql = statement }, cancellation);
            await foreach (var row in reader.ReadAsync(cancellation))
            {
                Assert.NotNull(row);
            }
        });
        return failure.Code;
    }
}
