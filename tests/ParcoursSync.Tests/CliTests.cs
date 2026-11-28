using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ParcoursSync.Cli;
using ParcoursSync.Core.Configuration;
using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Security;
using ParcoursSync.Core.Storage;

namespace ParcoursSync.Tests;

/// <summary>Vérifie les commandes publiques, leurs codes de sortie et leur intégration aux deux connexions.</summary>
public sealed class CliTests
{
    /// <summary>Exerce la configuration, l’import, l’export et l’historique via les commandes publiques.</summary>
    [Fact]
    public async Task InvokeAsync_InitValidateImportExportAndHistory_WorkThroughPublicCommands()
    {
        var scratch = Environment.GetEnvironmentVariable("PARCOURS_SYNC_TEST_SCRATCH") ?? Path.GetTempPath();
        var directory = Directory.CreateDirectory(Path.Combine(scratch, $"cli-test-{Guid.NewGuid():N}"));

        var path = Path.Combine(directory.FullName, "simulation.json");
        var export = Path.Combine(directory.FullName, "export.json");
        var connection = new SqliteConnectionStringBuilder
        {
            Pooling = false,
            DataSource = Path.Combine(directory.FullName, "magasin.db"),
        };
        try
        {
            Assert.Equal(0, (await RunAsync("init", path)).Code);
            Assert.Equal(1, (await RunAsync("init", path)).Code);
            Assert.Equal(0, (await RunAsync("validate", path, "--offline")).Code);
            Assert.Equal(0, (await RunAsync("validate", path)).Code);
            var initial = ProjectJson.Deserialize(await File.ReadAllTextAsync(path));
            var edited = initial with
            {
                Source = new SourceSettings { ConnectionString = "connexion-fictive" },
                Target = initial.Target with { BaseUrl = "http://127.0.0.1:1", ApiKey = "jeton-fictif" },
            };
            await File.WriteAllTextAsync(path, ProjectJson.Serialize(edited));
            Assert.Equal(0, (await StoredAsync("import", path)).Code);
            Assert.Equal(1, (await StoredAsync("import", path)).Code);
            Assert.Equal(0, (await StoredAsync("export", "simulation", export)).Code);
            var exported = ProjectJson.Deserialize(await File.ReadAllTextAsync(export));
            Assert.Empty(exported.Source.ConnectionString);
            Assert.Empty(exported.Target.ApiKey);
            Assert.Equal(1, (await StoredAsync("export", "introuvable", export)).Code);
            var simulation = await StoredAsync("run", path, "--dry-run", "--json");
            Assert.Equal(0, simulation.Code);
            using var result = JsonDocument.Parse(simulation.Output);
            Assert.Equal(initial.Id, result.RootElement.GetProperty("run").GetProperty("projectId").GetGuid());
            Assert.True(result.RootElement.GetProperty("run").GetProperty("isDryRun").GetBoolean());
            using var history = JsonDocument.Parse((await StoredAsync("runs", "--project", "simulation", "--json")).Output);
            Assert.Equal(1, history.RootElement.GetProperty("total").GetInt32());
            var text = await StoredAsync("runs");
            Assert.Contains("réussie", text.Output, StringComparison.Ordinal);
            var status = new SyncStore(new StorageProviderFactory(connection.ConnectionString),
                new LocalSecretProtector(new EphemeralDataProtectionProvider()));
            var at = DateTimeOffset.UtcNow;
            var active = new RunInfo(Guid.NewGuid(), initial.Id, RunTrigger.Cli, RunStatus.Running, false, false, at,
                null, null, "test", "1.0");
            await status.StartRunAsync(active, CancellationToken.None);
            Assert.Contains("en cours", (await StoredAsync("runs")).Output, StringComparison.Ordinal);
            await status.FinishRunAsync(active.Id, RunStatus.Cancelled, at, null, CancellationToken.None);
            Assert.Contains("annulée", (await StoredAsync("runs")).Output, StringComparison.Ordinal);
            var failure = await RunAsync("run", path, "--storage", "chaîne-invalide", "--data-path", directory.FullName);
            Assert.Equal(1, failure.Code);

            var test = await StoredAsync("test-connection", path);
            Assert.Equal(1, test.Code);
            Assert.Contains("source", test.Output, StringComparison.Ordinal);

            await File.WriteAllTextAsync(path, "{");
            Assert.Equal(1, (await RunAsync("validate", path, "--offline")).Code);
            await File.WriteAllTextAsync(path, ProjectJson.Serialize(edited with { Name = string.Empty }));
            var invalid = await RunAsync("validate", path, "--offline");
            Assert.Equal(1, invalid.Code);
            Assert.Contains("$.name", invalid.Error, StringComparison.Ordinal);
        }
        finally
        {
            directory.Delete(recursive: true);
        }

        Task<CommandResult> StoredAsync(params string[] args) =>
            RunAsync([.. args, "--data-path", directory.FullName, "--storage", connection.ConnectionString]);
    }

    /// <summary>Vérifie le code d’échec sans reproduire les arguments soumis.</summary>
    [Fact]
    public async Task InvokeAsync_InvalidArguments_ReturnsFailureWithoutEchoingInput()
    {
        var result = await RunAsync("--jeton-fictif");

        Assert.Equal(1, result.Code);
        Assert.DoesNotContain("jeton-fictif", result.Error, StringComparison.Ordinal);
    }

    /// <summary>Vérifie le point d’entrée de l’aide et la création des contextes pour les migrations.</summary>
    [Fact]
    public async Task Main_HelpAndDesignTimeFactories_AreAvailable()
    {
        Assert.Equal(0, await ParcoursSync.Cli.Program.Main(["--help"]));
        var design = new DesignTimeStorageFactory();
        await using var sqlite = design.CreateDbContext([]);
        await using var sqlServer = design.CreateDbContext(["sqlserver"]);
        Assert.True(sqlite.Database.IsSqlite());
        Assert.True(sqlServer.Database.IsSqlServer());
    }

    /// <summary>Vérifie les messages français de réservation concurrente et d’annulation.</summary>
    [Fact]
    public async Task TryAsync_DuplicateRunAndCancellation_ProduceFrenchErrors()
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var cli = new CliCommands(output, error);

        Assert.Equal(1, await cli.TryAsync(() => Task.FromException<int>(new RunInProgressException())));
        Assert.Equal(1, await cli.TryAsync(() => Task.FromCanceled<int>(new CancellationToken(canceled: true))));
        Assert.Contains("Une exécution est déjà en cours", error.ToString(), StringComparison.Ordinal);
        Assert.Contains("Opération annulée", error.ToString(), StringComparison.Ordinal);
    }

    /// <summary>Exerce la CLI avec SQL Server et un serveur HTTP de test pour vérifier la réussite, le résultat partiel et le rejet de schéma.</summary>
    [SqlServerFact]
    [Trait("Category", "SqlServer")]
    public async Task InvokeAsync_RealSourceAndHttpTarget_ReportsSuccessPartialAndBadShape()
    {
        var scratch = Environment.GetEnvironmentVariable("PARCOURS_SYNC_TEST_SCRATCH") ?? Path.GetTempPath();
        var directory = Directory.CreateDirectory(Path.Combine(scratch, $"cli-source-{Guid.NewGuid():N}"));
        var path = Path.Combine(directory.FullName, "import.json");
        var storage = new SqliteConnectionStringBuilder { Pooling = false, DataSource = Path.Combine(directory.FullName, "store.db") };
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var target = builder.Build();
        var requests = 0;
        target.MapGet("/api/v1/sites", () => Results.Ok());
        target.MapPut("/api/v1/sites/{id}", () =>
        {
            Interlocked.Increment(ref requests);
            return Results.Created();
        });
        try
        {
            await target.StartAsync();
            var definition = new Project
            {
                Name = "simulation",
                Source = new SourceSettings { ConnectionString = "${PARCOURS_SYNC_TEST_SQLSERVER}" },
                Target = new TargetSettings { BaseUrl = target.Urls.Single(), ApiKey = "valeur-fictive" },
                Sets = [
                    new SyncSet
                    {
                        Name = "sites",
                        Sql = "SELECT 1 AS id, N'Simulation' AS name",
                        Request = new RequestTemplate { Path = "/api/v1/sites/{id}" },
                    },
                ],
            };
            await SaveAsync(definition);

            await SaveAsync(definition with { Sets = [..definition.Sets, new SyncSet
            {
                Name = "Ignoré",
                Enabled = false,
                Sql = "SELECT absente",
                Request = new RequestTemplate { Path = "/api/v1/sites/{id}" },
            }] });
            Assert.Equal(0, (await StoredAsync("validate", path)).Code);
            await SaveAsync(definition);
            Assert.Equal(0, (await StoredAsync("test-connection", path)).Code);
            Assert.Equal(0, (await StoredAsync("run", path)).Code);
            Assert.Equal(0, (await StoredAsync("run", path)).Code);
            Assert.Equal(1, requests);

            var invalid = definition with
            {
                Sets = [definition.Sets[0] with { Request = new RequestTemplate { Path = "/api/v1/sites/{introuvable}" } }],
            };
            await SaveAsync(invalid);
            var rejected = await StoredAsync("validate", path);
            Assert.Equal(1, rejected.Code);
            Assert.Contains("$.sets[0].request.path", rejected.Error, StringComparison.Ordinal);
            await SaveAsync(definition with
            {
                Sets = [definition.Sets[0] with { Sql = "SELECT absente", StopOnError = false }],
            });
            Assert.Equal(1, (await StoredAsync("validate", path)).Code);
            Assert.Equal(2, (await StoredAsync("run", path)).Code);
            var disconnected = definition with { Source = new SourceSettings { ConnectionString = "invalide" } };
            await SaveAsync(disconnected);
            Assert.Equal(1, (await StoredAsync("validate", path)).Code);
            Assert.Equal(1, (await StoredAsync("run", path)).Code);
        }
        finally
        {
            await target.StopAsync();
            directory.Delete(recursive: true);
        }

        Task SaveAsync(Project project) => File.WriteAllTextAsync(path, ProjectJson.Serialize(project));
        Task<CommandResult> StoredAsync(params string[] args) =>
            RunAsync([.. args, "--data-path", directory.FullName, "--storage", storage.ConnectionString]);
    }

    /// <summary>Invoque la CLI avec des flux capturés pour contrôler sa sortie.</summary>
    private static async Task<CommandResult> RunAsync(params string[] args)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var code = await CliApplication.InvokeAsync(args, output, error, CancellationToken.None);
        return new CommandResult(code, output.ToString(), error.ToString());
    }

    /// <summary>Réunit le code de sortie et les flux capturés d’une commande.</summary>
    /// <param name="Code">Code de sortie de la commande.</param>
    /// <param name="Output">Sortie standard capturée.</param>
    /// <param name="Error">Sortie d’erreur capturée.</param>
    private sealed record CommandResult(int Code, string Output, string Error);
}
