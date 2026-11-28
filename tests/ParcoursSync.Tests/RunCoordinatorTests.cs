using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Engine;
using ParcoursSync.Core.Parcours;
using ParcoursSync.Core.Sources;
using ParcoursSync.Core.Storage;
using ParcoursSync.Service;

namespace ParcoursSync.Tests;

/// <summary>Vérifie l’arrêt et les échecs de finalisation des exécutions actives.</summary>
public sealed class RunCoordinatorTests
{
    /// <summary>Vérifie que l’arrêt attend l’enregistrement de l’état annulé.</summary>
    [Fact]
    public async Task StopAsync_RunningExecution_WaitsForPersistentCancellation()
    {
        var scratch = Environment.GetEnvironmentVariable("PARCOURS_SYNC_TEST_SCRATCH") ?? Path.GetTempPath();
        var directory = Directory.CreateDirectory(Path.Combine(scratch, $"stop-test-{Guid.NewGuid():N}"));
        var store = new ExecutionStore(false);
        var source = new PausedSource();
        var logger = new ObservationLogger<RunCoordinator>();
        var coordinator = Create(store, source, directory.FullName, logger);
        var project = ProjectDefinition() with
        {
            Sets = [new SyncSet
            {
                Id = Guid.NewGuid(),
                Name = "Sites",
                Sql = "définition",
                Request = new RequestTemplate { Path = "/api/v1/sites/{id}" },
            }],
        };
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await coordinator.StartRunAsync(project, RunTrigger.Manual, new RunOptions(), timeout.Token);
            await source.Started.Task.WaitAsync(timeout.Token);

            await coordinator.StopAsync(timeout.Token);

            Assert.Equal(RunStatus.Cancelled, await store.Finished.Task.WaitAsync(timeout.Token));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Vérifie qu’un échec de finalisation est journalisé sans son détail sensible.</summary>
    [Fact]
    public async Task StartRunAsync_FailedFinalization_WritesSanitizedLog()
    {
        var logger = new ObservationLogger<RunCoordinator>();
        var store = new ExecutionStore(true);
        var coordinator = Create(store, new PausedSource(), Path.GetTempPath(), logger);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        await coordinator.StartRunAsync(ProjectDefinition(), RunTrigger.Manual, new RunOptions(), timeout.Token);

        var message = await logger.Error.Task.WaitAsync(timeout.Token);
        Assert.Contains("Impossible de terminer", message, StringComparison.Ordinal);
        Assert.DoesNotContain("valeur-fictive", message, StringComparison.Ordinal);
    }

    /// <summary>Construit un coordinateur dont les frontières sont contrôlées par le test.</summary>
    private static RunCoordinator Create(
        ISyncStore store, IRowSource source, string directory, ILogger<RunCoordinator> logger) =>
        new(new SyncRunner(store, source, new DryRunParcoursClient(), TimeProvider.System, new ExecutionSettings(directory)),
            new RunEvents(), new TestLifetime(), logger);

    /// <summary>Prépare une définition minimale pour réserver le projet.</summary>
    private static Project ProjectDefinition() => new()
    {
        Id = Guid.NewGuid(),
        Name = "simulation",
        Source = new SourceSettings { ConnectionString = "connexion-fictive" },
        Target = new TargetSettings { BaseUrl = "https://example.test", ApiKey = "jeton-fictif" },
    };

    /// <summary>Simule un hôte qui n’émet aucun signal d’arrêt.</summary>
    private sealed class TestLifetime : IHostApplicationLifetime
    {
        /// <summary>Jeton neutre du démarrage de l’hôte simulé.</summary>
        public CancellationToken ApplicationStarted => CancellationToken.None;
        /// <summary>Jeton neutre de début d’arrêt de l’hôte simulé.</summary>
        public CancellationToken ApplicationStopping => CancellationToken.None;
        /// <summary>Jeton neutre de fin d’arrêt de l’hôte simulé.</summary>
        public CancellationToken ApplicationStopped => CancellationToken.None;
        /// <summary>Accepte une demande d’arrêt sans agir sur le processus des tests.</summary>
        public void StopApplication() { }
    }

    /// <summary>Bloque la première lecture jusqu’à ce que l’exécution soit annulée.</summary>
    private sealed class PausedSource : IRowSource
    {
        /// <summary>Signal qui indique que l’exécution est bloquée dans l’ouverture de la source.</summary>
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Signale le début de la lecture puis attend l’annulation.</summary>
        public async Task<IRowReader> OpenAsync(SourceSettings source, SyncSet definition, CancellationToken cancellationToken)
        {
            Started.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("La lecture devait être annulée.");
        }

        /// <summary>Simule une connexion source disponible.</summary>
        public Task TestConnectionAsync(SourceSettings source, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    /// <summary>Faux magasin qui observe la finalisation ou lui injecte une erreur.</summary>
    private sealed class ExecutionStore(bool failOnFinish) : ISyncStore
    {
        /// <summary>Signal contenant l’état qui a été enregistré à la fin de l’exécution.</summary>
        public TaskCompletionSource<RunStatus> Finished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Simule la réservation du projet.</summary>
        public Task StartRunAsync(RunInfo run, CancellationToken cancellationToken) => Task.CompletedTask;

        /// <summary>Capture la finalisation ou simule le défaut de persistance demandé.</summary>
        public Task FinishRunAsync(Guid id, RunStatus status, DateTimeOffset at, string? failureMessage, CancellationToken cancellationToken)
        {
            if (failOnFinish)
            {
                return Task.FromException(new IOException("valeur-fictive"));
            }

            Finished.TrySetResult(status);
            return Task.CompletedTask;
        }

        /// <summary>Accepte le bilan du set dans le scénario de cycle de vie.</summary>
        public Task SaveSetRunAsync(SetRunInfo run, CancellationToken cancellationToken) => Task.CompletedTask;

        /// <summary>Signale que la lecture d’états sort du scénario du faux magasin.</summary>
        public Task<IReadOnlyDictionary<string, StoredRowState>> ReadRowsAsync(
            Guid projectId, Guid setId, IReadOnlyList<string> keys, bool includeValues, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        /// <summary>Signale que la recherche des disparitions sort du scénario du faux magasin.</summary>
        public Task<IReadOnlyList<StoredRowState>> ReadMissingAsync(
            Guid projectId, Guid setId, Guid runId, string? afterKeyHash, int take, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        /// <summary>Signale qu’aucune mutation ne doit parvenir à ce faux magasin.</summary>
        public Task ApplyRowsAsync(
            RunInfo run, Guid setId, Guid setRunId, IReadOnlyList<RowMutation> changes, DateTimeOffset at, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        /// <summary>Accepte le journal de progression sans le conserver dans le faux magasin.</summary>
        public Task AddLogAsync(RunLog log, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
