using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ParcoursSync.Core.Configuration;
using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Engine;
using ParcoursSync.Core.Parcours;
using ParcoursSync.Core.Security;
using ParcoursSync.Core.Sources;
using ParcoursSync.Core.Storage;

namespace ParcoursSync.Tests;

/// <summary>Vérifie les réexécutions, la reprise et les erreurs du moteur avec des frontières contrôlées.</summary>
public sealed class SyncRunnerTests
{
    /// <summary>Vérifie qu’une simulation laisse intact l’état synchronisé et que les rejeux appliquent la politique prévue.</summary>
    [Fact]
    public async Task RunAsync_DryRunAndReplays_PreserveRemoteAndLocalState()
    {
        await using var fixture = await Fixture.CreateAsync(Set("sites", deleteMissing: true));
        fixture.Source.Rows["sites"] = [Row("A", "Un"), Row("B", "Deux")];

        var first = await fixture.RunAsync();
        fixture.Source.Rows["sites"] = [Row("A", "Modifié")];
        var dry = await fixture.RunAsync(new RunOptions(DryRun: true));
        var real = await fixture.RunAsync();
        var replay = await fixture.RunAsync();

        Assert.Equal(RunStatus.Succeeded, first.Status);
        Assert.True(dry.IsDryRun);
        Assert.Equal(RunStatus.Succeeded, real.Status);
        Assert.Equal(RunStatus.Succeeded, replay.Status);
        Assert.Equal(["PUT /api/v1/sites/A", "PUT /api/v1/sites/B", "PUT /api/v1/sites/A", "DELETE /api/v1/sites/B"],
            fixture.Client.Calls);
        var cached = Assert.Single(await fixture.Store.ListSetsAsync(replay.Id, CancellationToken.None));
        Assert.Equal(1, cached.Counters.Unchanged);
        var planned = Assert.Single(await fixture.Store.ListSetsAsync(dry.Id, CancellationToken.None));
        Assert.Equal(1, planned.Counters.Removed);
    }

    /// <summary>Vérifie qu’une clé en double lue à la fin bloque tous les envois du set.</summary>
    [Fact]
    public async Task RunAsync_DuplicateAtEnd_DoesNotSendAnyRow()
    {
        await using var fixture = await Fixture.CreateAsync(Set("sites"));
        fixture.Source.Rows["sites"] = [Row("A", "Un"), Row("B", "Deux"), Row("A", "Doublon")];

        var result = await fixture.RunAsync();

        Assert.Equal(RunStatus.Failed, result.Status);
        Assert.Empty(fixture.Client.Calls);
        Assert.Equal(SetRunStatus.Failed, Assert.Single(await fixture.Store.ListSetsAsync(result.Id, CancellationToken.None)).Status);
    }

    /// <summary>Vérifie que le rejet d’une ligne interrompt ou poursuit le set selon sa configuration.</summary>
    [Theory]
    [InlineData(true, RunStatus.Failed, SetRunStatus.Skipped)]
    [InlineData(false, RunStatus.Partial, SetRunStatus.Succeeded)]
    public async Task RunAsync_RejectedRow_RespectsStopOnError(bool stop, RunStatus expected, SetRunStatus expectedNext)
    {
        await using var fixture = await Fixture.CreateAsync(Set("sites") with { StopOnError = stop }, Set("locaux"));
        fixture.Source.Rows["sites"] = [Row("A", "Un")];
        fixture.Source.Rows["locaux"] = [Row("B", "Deux")];
        fixture.Client.Response = request => request.Path.EndsWith("/A", StringComparison.Ordinal)
            ? new ApiOutcome(ApiOutcomeKind.Rejected, 422, "dependency.missing") : new ApiOutcome(ApiOutcomeKind.Created, 201);

        var result = await fixture.RunAsync();

        var sets = await fixture.Store.ListSetsAsync(result.Id, CancellationToken.None);
        Assert.Equal(expected, result.Status);
        Assert.Equal(expectedNext, sets[1].Status);
        Assert.Equal(1, sets[0].Counters.Failed);
    }

    /// <summary>Vérifie que la lecture incomplète interdit les écritures et les suppressions à la cible.</summary>
    [Fact]
    public async Task RunAsync_SourceInterrupted_DoesNotSendOrDelete()
    {
        await using var fixture = await Fixture.CreateAsync(Set("sites", deleteMissing: true));
        fixture.Source.Rows["sites"] = [Row("A", "Un"), Row("B", "Deux")];
        await fixture.RunAsync();
        fixture.Client.Calls.Clear();
        fixture.Source.Rows["sites"] = [Row("A", "Modifié")];
        fixture.Source.Interrupted = true;

        var result = await fixture.RunAsync();

        Assert.Equal(RunStatus.Failed, result.Status);
        Assert.Empty(fixture.Client.Calls);
    }

    /// <summary>Vérifie que le rejeu d’un lot partiel renvoie seulement les lignes sans succès confirmé.</summary>
    [Fact]
    public async Task RunAsync_PartiallyRejectedBatch_ReplaysOnlyRejectedRows()
    {
        var batch = Set("présences") with
        {
            Mode = SyncMode.Batch,
            Request = new RequestTemplate { Path = "/api/v1/presences" },
            Batch = new BatchSettings { Size = 2 },
            StopOnError = false,
        };
        await using var fixture = await Fixture.CreateAsync(batch);
        fixture.Source.Rows["présences"] = [Row("A", "Un"), Row("B", "Deux")];
        fixture.Client.BatchResponse = _ =>
        [
            new ApiOutcome(ApiOutcomeKind.Created, 200),
            new ApiOutcome(ApiOutcomeKind.Rejected, 200, "dependency.missing"),
        ];

        var initial = await fixture.RunAsync();
        fixture.Client.BatchResponse = count => Enumerable.Repeat(new ApiOutcome(ApiOutcomeKind.Created, 200), count).ToArray();
        var replay = await fixture.RunAsync();

        Assert.Equal(RunStatus.Partial, initial.Status);
        Assert.Equal([2, 1], fixture.Client.BatchSizes);
        var final = Assert.Single(await fixture.Store.ListSetsAsync(replay.Id, CancellationToken.None));
        Assert.Equal(1, final.Counters.Unchanged);
        Assert.Equal(1, final.Counters.New);
    }

    /// <summary>Vérifie l’arrêt des lots suivants lorsqu’un lot est rejeté et que l’arrêt est configuré.</summary>
    [Fact]
    public async Task RunAsync_RejectedBatchWithStop_SkipsLaterChunks()
    {
        var batch = Set("présences") with
        {
            Mode = SyncMode.Batch,
            Request = new RequestTemplate { Path = "/api/v1/presences" },
            Batch = new BatchSettings { Size = 2 },
        };
        await using var fixture = await Fixture.CreateAsync(batch);
        fixture.Source.Rows["présences"] = [Row("A", "Un"), Row("B", "Deux"), Row("C", "Trois")];
        fixture.Client.BatchResponse = _ => [new ApiOutcome(ApiOutcomeKind.Rejected, 422), new ApiOutcome(ApiOutcomeKind.Created, 200)];

        var result = await fixture.RunAsync();

        Assert.Equal(RunStatus.Failed, result.Status);
        Assert.Equal(2, Assert.Single(fixture.Client.BatchSizes));
    }

    /// <summary>Vérifie que les disparitions non traitées après un refus restent à traiter au rejeu.</summary>
    [Fact]
    public async Task RunAsync_RejectedDeleteWithStop_LeavesOtherMissingRowsForReplay()
    {
        await using var fixture = await Fixture.CreateAsync(Set("sites", deleteMissing: true));
        fixture.Source.Rows["sites"] = [Row("A", "Un"), Row("B", "Deux")];
        await fixture.RunAsync();
        fixture.Source.Rows["sites"] = [];
        fixture.Client.Calls.Clear();
        fixture.Client.Response = _ => new ApiOutcome(ApiOutcomeKind.Rejected, 422);

        var result = await fixture.RunAsync();

        Assert.Equal(RunStatus.Failed, result.Status);
        Assert.StartsWith("DELETE ", Assert.Single(fixture.Client.Calls), StringComparison.Ordinal);
    }

    /// <summary>Vérifie qu’une disparition ignorée ne se répète dans l’historique qu’après le retour de la ligne.</summary>
    [Fact]
    public async Task RunAsync_IgnoredMissingRow_IsReportedOnceUntilItReturns()
    {
        await using var fixture = await Fixture.CreateAsync(Set("sites"));
        fixture.Source.Rows["sites"] = [Row("A", "Un")];
        await fixture.RunAsync();
        fixture.Source.Rows["sites"] = [];
        var missing = await fixture.RunAsync();
        var stillMissing = await fixture.RunAsync();

        Assert.Equal(1, Assert.Single(await fixture.Store.ListSetsAsync(missing.Id, CancellationToken.None)).Counters.Removed);
        Assert.Equal(0, Assert.Single(await fixture.Store.ListSetsAsync(stillMissing.Id, CancellationToken.None)).Counters.Removed);
        Assert.Single(fixture.Client.Calls);
    }

    /// <summary>Vérifie la persistance de chaque mutation de part et d’autre de la limite de lot du magasin.</summary>
    [Fact]
    public async Task RunAsync_ChunkBoundary_PersistsEveryReadRow()
    {
        await using var fixture = await Fixture.CreateAsync(Set("sites"));
        fixture.Source.Rows["sites"] = Enumerable.Range(1, 501).Select(index =>
            Row(index.ToString(System.Globalization.CultureInfo.InvariantCulture), "Exemple")).ToArray();

        var initial = await fixture.RunAsync();
        var result = Assert.Single(await fixture.Store.ListSetsAsync(initial.Id, CancellationToken.None));

        Assert.Equal(501, result.Counters.New);
        Assert.Equal(501, fixture.Client.Calls.Count);
    }

    /// <summary>Vérifie l’inscription des lignes en échec lorsque le chemin ou le résultat du lot est invalide.</summary>
    [Fact]
    public async Task RunAsync_InvalidPathAndMalformedBatch_RecordsFailedRows()
    {
        var invalid = Set("sites") with
        {
            Request = new RequestTemplate { Path = "/api/v1/sites/{name}" },
            StopOnError = false,
        };
        var batch = Set("présences") with
        {
            Mode = SyncMode.Batch,
            Request = new RequestTemplate { Path = "/api/v1/presences" },
            StopOnError = false,
        };
        await using var fixture = await Fixture.CreateAsync(invalid, batch);
        fixture.Source.Rows["sites"] = [new RowSnapshot([new("id", "A"), new("name", null)])];
        fixture.Source.Rows["présences"] = [Row("B", "Deux")];
        fixture.Client.BatchResponse = _ => [];

        var run = await fixture.RunAsync();

        Assert.Equal(RunStatus.Partial, run.Status);
        var results = await fixture.Store.ListSetsAsync(run.Id, CancellationToken.None);
        Assert.All(results, result => Assert.Equal(1, result.Counters.Failed));
        Assert.Equal("PUT /api/v1/presences", Assert.Single(fixture.Client.Calls));
    }

    /// <summary>Vérifie le caractère fatal d’une source indisponible, même si le set permet de continuer après un rejet.</summary>
    [Fact]
    public async Task RunAsync_DisconnectedSource_StopsEvenWhenContinuationWasRequested()
    {
        await using var fixture = await Fixture.CreateAsync(Set("sites") with { StopOnError = false }, Set("locaux"));
        fixture.Source.Failure = new SourceUnavailableException();

        var run = await fixture.RunAsync();

        Assert.Equal(RunStatus.Failed, run.Status);
        Assert.Equal(SetRunStatus.Skipped, (await fixture.Store.ListSetsAsync(run.Id, CancellationToken.None))[1].Status);
        Assert.Empty(fixture.Client.Calls);
    }

    /// <summary>Vérifie que l’annulation clôt le run et libère le projet avant ou pendant un set.</summary>
    [Theory]
    [InlineData("run-started", false)]
    [InlineData("set-progress", true)]
    public async Task RunAsync_CancelledBeforeOrDuringSet_ReleasesProject(string cancelOn, bool setStarted)
    {
        await using var fixture = await Fixture.CreateAsync(Set("sites"), Set("locaux"));
        fixture.Source.Rows["sites"] = [Row("A", "Un")];
        fixture.Source.Rows["locaux"] = [Row("B", "Deux")];
        using var cancellation = new CancellationTokenSource();
        var observer = new Observer(update =>
        {
            if (update.Kind == cancelOn)
            {
                cancellation.Cancel();
            }
        });

        var run = await fixture.Runner.RunAsync(fixture.Project, RunTrigger.Cli, new RunOptions(), observer, cancellation.Token);

        Assert.Equal(RunStatus.Cancelled, run.Status);
        Assert.Null(run.Error);
        var sets = await fixture.Store.ListSetsAsync(run.Id, CancellationToken.None);
        if (setStarted)
        {
            Assert.Equal(SetRunStatus.Cancelled, Assert.Single(sets).Status);
        }
        else
        {
            Assert.Empty(sets);
        }
        Assert.Empty(fixture.Client.Calls);

        var retry = await fixture.RunAsync();

        Assert.Equal(RunStatus.Succeeded, retry.Status);
        Assert.Equal(2, fixture.Client.Calls.Count);
    }

    /// <summary>Vérifie que le schéma incohérent est rejeté avant les écritures.</summary>
    [Fact]
    public async Task RunAsync_InconsistentSourceSchema_RejectsBeforeWriting()
    {
        await using var fixture = await Fixture.CreateAsync(Set("sites"));
        fixture.Source.Rows["sites"] = [Row("A", "Un")];
        fixture.Source.Columns = ["autre"];

        var run = await fixture.RunAsync();

        Assert.Equal(RunStatus.Failed, run.Status);
        Assert.Empty(fixture.Client.Calls);
    }

    /// <summary>Vérifie qu’un type non pris en charge empêche les appels à la cible.</summary>
    [Fact]
    public async Task RunAsync_UnsupportedSourceType_RejectsBeforeWriting()
    {
        await using var fixture = await Fixture.CreateAsync(Set("sites"));
        fixture.Source.Rows["sites"] = [new RowSnapshot([new("id", "A"), new("name", double.NaN)])];

        var run = await fixture.RunAsync();

        Assert.Equal(RunStatus.Failed, run.Status);
        Assert.Empty(fixture.Client.Calls);
    }

    /// <summary>Vérifie qu’une erreur inattendue ne laisse pas le projet réservé.</summary>
    [Fact]
    public async Task RunAsync_UnexpectedSourceFailure_ClosesActiveRun()
    {
        await using var fixture = await Fixture.CreateAsync(Set("sites"));
        fixture.Source.Failure = new InvalidOperationException("valeur-fictive");
        var failed = await fixture.RunAsync();
        Assert.Equal(RunStatus.Failed, failed.Status);
        Assert.DoesNotContain("valeur-fictive", failed.Error!, StringComparison.Ordinal);

        fixture.Source.Failure = null;
        fixture.Source.Rows["sites"] = [Row("A", "Un")];
        var retry = await fixture.RunAsync();

        Assert.Equal(RunStatus.Succeeded, retry.Status);
    }

    /// <summary>Vérifie la clôture du run lorsqu’un observateur échoue avant le premier set.</summary>
    [Fact]
    public async Task ExecuteAsync_ObserverFailureBeforeFirstSet_RecordsFailedRun()
    {
        await using var fixture = await Fixture.CreateAsync(Set("sites"));
        var observer = new Observer(update =>
        {
            if (update.Kind == "run-started")
            {
                throw new InvalidOperationException("valeur-fictive");
            }
        });

        var run = await fixture.Runner.RunAsync(fixture.Project, RunTrigger.Cli, new RunOptions(), observer, CancellationToken.None);

        Assert.Equal(RunStatus.Failed, run.Status);
        Assert.DoesNotContain("valeur-fictive", run.Error!, StringComparison.Ordinal);
    }

    /// <summary>Vérifie que la réservation refuse un projet non enregistré ou un set inconnu.</summary>
    [Fact]
    public async Task ReserveAsync_UnsavedOrUnknownSet_RejectsDefinition()
    {
        await using var fixture = await Fixture.CreateAsync(Set("sites"));
        var runner = fixture.Runner;
        var selection = new RunOptions(SetIds: new HashSet<Guid> { Guid.NewGuid() });

        var error = await Assert.ThrowsAsync<ProjectDefinitionException>(() => runner.ReserveAsync(
            fixture.Project with { Id = Guid.Empty }, RunTrigger.Cli, selection, CancellationToken.None));

        Assert.Contains(error.Errors, finding => finding.Code == "missing_identity");
        Assert.Contains(error.Errors, finding => finding.Code == "unknown_set");
    }

    /// <summary>Construit une définition de set minimale pour le scénario.</summary>
    private static SyncSet Set(string name, bool deleteMissing = false) => new()
    {
        Name = name,
        Sql = "définition",
        Request = new RequestTemplate { Path = "/api/v1/" + name + "/{id}" },
        OnMissing = deleteMissing ? MissingBehavior.Delete : MissingBehavior.Ignore,
        DeleteRequest = deleteMissing ? new DeleteRequestTemplate { Path = "/api/v1/" + name + "/{id}" } : null,
    };

    /// <summary>Construit une ligne d’essai à partir des valeurs du scénario.</summary>
    private static RowSnapshot Row(string id, string value) => new([new("id", id), new("name", value)]);

    /// <summary>Possède le magasin et les frontières factices d’un test de synchronisation.</summary>
    private sealed class Fixture(string directory, StorageProviderFactory provider, Project project, SyncStore store) : IAsyncDisposable
    {
        /// <summary>Source que le test configure avant le run.</summary>
        public FakeSource Source { get; } = new();
        /// <summary>Cible factice qui observe les opérations envoyées.</summary>
        public FakeClient Client { get; } = new();
        /// <summary>Magasin du test utilisé pour contrôler la persistance.</summary>
        public SyncStore Store { get; } = store;
        /// <summary>Définition enregistrée que les exécutions successives partagent.</summary>
        public Project Project { get; } = project;
        /// <summary>Moteur assemblé avec les dépendances du test.</summary>
        public SyncRunner Runner => new(Store, Source, Client, TimeProvider.System, new ExecutionSettings(directory));

        /// <summary>Crée le dossier, le magasin et le projet isolés du scénario.</summary>
        public static async Task<Fixture> CreateAsync(params SyncSet[] sets)
        {
            var scratch = Environment.GetEnvironmentVariable("PARCOURS_SYNC_TEST_SCRATCH") ?? Path.GetTempPath();
            var directory = Path.Combine(scratch, $"runner-test-{Guid.NewGuid():N}");
            var options = new SqliteConnectionStringBuilder { DataSource = Path.Combine(directory, "sync.db") };
            var provider = new StorageProviderFactory(options.ConnectionString);
            await provider.MigrateAsync(CancellationToken.None);
            var protector = new LocalSecretProtector(new EphemeralDataProtectionProvider());
            var projects = new ProjectStore(provider, protector, TimeProvider.System);
            var project = await projects.SaveAsync(new Project
            {
                Name = "simulation",
                Source = new SourceSettings { ConnectionString = "${SOURCE}" },
                Target = new TargetSettings { BaseUrl = "https://example.test", ApiKey = "${TOKEN}" },
                Sets = sets,
            }, matchName: false, CancellationToken.None);
            return new Fixture(directory, provider, project, new SyncStore(provider, protector));
        }

        /// <summary>Lance une exécution de la définition de test avec les options demandées.</summary>
        public Task<RunInfo> RunAsync(RunOptions? options = null)
        {
            return Runner.RunAsync(Project, RunTrigger.Cli, options ?? new RunOptions(), null, CancellationToken.None);
        }

        /// <summary>Libère les ressources du scénario et son répertoire temporaire.</summary>
        public async ValueTask DisposeAsync()
        {
            await using var database = provider.CreateContext();
            await database.Database.EnsureDeletedAsync(CancellationToken.None);
            Directory.Delete(directory);
        }
    }

    /// <summary>Permet de fournir un jeu de lignes ou une erreur contrôlée au moteur.</summary>
    private sealed class FakeSource : IRowSource
    {
        /// <summary>Lignes à exposer lors de la prochaine lecture.</summary>
        public Dictionary<string, RowSnapshot[]> Rows { get; } = new(StringComparer.Ordinal);
        /// <summary>Indique que l’énumération doit s’interrompre pendant la lecture.</summary>
        public bool Interrupted { get; set; }
        /// <summary>Schéma de colonnes choisi par le test.</summary>
        public IReadOnlyList<string> Columns { get; set; } = ["id", "name"];
        /// <summary>Erreur à propager au moment de l’ouverture de la source.</summary>
        public Exception? Failure { get; set; }

        /// <summary>Construit le lecteur du scénario ou déclenche son erreur d’ouverture.</summary>
        public Task<IRowReader> OpenAsync(SourceSettings source, SyncSet definition, CancellationToken cancellationToken) =>
            Failure is null
                ? Task.FromResult<IRowReader>(new FakeReader(Rows[definition.Name], Columns, Interrupted))
                : Task.FromException<IRowReader>(Failure);

        /// <summary>Simule le contrôle de connexion de la source.</summary>
        public Task TestConnectionAsync(SourceSettings source, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    /// <summary>Énumère les lignes imposées par le test, éventuellement avec interruption.</summary>
    private sealed class FakeReader(RowSnapshot[] rows, IReadOnlyList<string> columns, bool interrupted) : IRowReader
    {
        /// <summary>Schéma déclaré avant l’énumération du scénario.</summary>
        public IReadOnlyList<string> Columns { get; } = columns;

        /// <summary>Énumère les données d’essai puis applique l’éventuelle interruption.</summary>
        public async IAsyncEnumerable<RowSnapshot> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            foreach (var row in rows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return row;
            }

            if (interrupted)
            {
                throw new SourceQueryException();
            }
        }

        /// <summary>Termine l’utilisation du lecteur factice.</summary>
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    /// <summary>Déclenche le comportement d’observation requis par le test.</summary>
    private sealed class Observer(Action<RunEvent> handle) : IRunObserver
    {
        /// <summary>Applique le comportement prévu par le test lors de la réception d’un événement.</summary>
        public Task OnEventAsync(RunEvent update, CancellationToken cancellationToken)
        {
            handle(update);
            return Task.CompletedTask;
        }
    }

    /// <summary>Capture les appels et fournit les résultats HTTP simulés par le test.</summary>
    private sealed class FakeClient : IParcoursClient
    {
        /// <summary>Appels observés pour vérifier l’ordre et la reprise.</summary>
        public List<string> Calls { get; } = [];
        /// <summary>Tailles reçues des appels groupés.</summary>
        public List<int> BatchSizes { get; } = [];
        /// <summary>Réponse configurée pour les opérations unitaires.</summary>
        public Func<ParcoursRequest, ApiOutcome> Response { get; set; } = _ => new ApiOutcome(ApiOutcomeKind.Created, 201);
        /// <summary>Réponse configurée pour les opérations en lots.</summary>
        public Func<int, IReadOnlyList<ApiOutcome>>? BatchResponse { get; set; }

        /// <summary>Simule la disponibilité de la cible.</summary>
        public Task<ApiOutcome> TestConnectionAsync(TargetSettings target, CancellationToken cancellationToken) =>
            Task.FromResult(new ApiOutcome(ApiOutcomeKind.Unchanged));

        /// <summary>Enregistre l’opération unitaire et retourne la réponse configurée.</summary>
        public Task<ApiOutcome> SendAsync(TargetSettings target, ParcoursRequest request, CancellationToken cancellationToken)
        {
            Calls.Add(request.Method + " " + request.Path);
            return Task.FromResult(Response(request));
        }

        /// <summary>Enregistre les requêtes du lot et retourne les résultats configurés.</summary>
        public Task<IReadOnlyList<ApiOutcome>> SendBatchAsync(
            TargetSettings target, ParcoursRequest request, int count, CancellationToken cancellationToken)
        {
            BatchSizes.Add(count);
            Calls.Add(request.Method + " " + request.Path);
            return Task.FromResult(BatchResponse?.Invoke(count) ?? Enumerable.Repeat(Response(request), count).ToArray());
        }
    }
}
