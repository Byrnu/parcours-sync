using System.Collections.Concurrent;
using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Engine;

namespace ParcoursSync.Service;

/// <summary>Démarre les runs indépendamment des requêtes et coordonne leur arrêt.</summary>
public sealed partial class RunCoordinator(
    SyncRunner runner,
    RunEvents events,
    IHostApplicationLifetime lifetime,
    ILogger<RunCoordinator> logger) : IHostedService
{
    /// <summary>Réservations et signaux de fin des exécutions surveillées par le service.</summary>
    private readonly ConcurrentDictionary<Guid, ActiveRun> _active = new();

    /// <summary>Réserve le projet puis démarre le traitement indépendamment de la requête HTTP.</summary>
    public async Task<RunInfo> StartRunAsync(Project project, RunTrigger trigger, RunOptions options, CancellationToken cancellationToken)
    {
        var run = await runner.ReserveAsync(project, trigger, options, cancellationToken);
        var active = new ActiveRun(lifetime.ApplicationStopping);
        _active.TryAdd(run.Id, active);
        _ = ExecuteAsync(project, run, options, active);
        return run;
    }

    /// <summary>Demande l’annulation d’une exécution encore suivie par le coordinateur.</summary>
    public bool Cancel(Guid id)
    {
        if (_active.TryGetValue(id, out var active))
        {
            active.Cancel();
            return true;
        }

        return false;
    }

    /// <summary>Initialise le cycle de vie du coordinateur sans démarrer d’exécution.</summary>
    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Demande l’annulation des runs actifs et attend leur finalisation.</summary>
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        var active = _active.Values.ToArray();
        foreach (var run in active)
        {
            run.Cancel();
        }

        await Task.WhenAll(active.Select(run => run.Completed.Task)).WaitAsync(cancellationToken);
    }

    /// <summary>Supervise le moteur et libère la réservation de suivi à la fin du traitement.</summary>
    private async Task ExecuteAsync(Project project, RunInfo run, RunOptions options, ActiveRun active)
    {
        await Task.Yield();
        try
        {
            await runner.ExecuteAsync(project, run, options, events, active.Token);
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            LogUnhandled(logger, run.Id);
        }
        finally
        {
            _active.TryRemove(run.Id, out _);
            active.Dispose();
            active.Completed.TrySetResult();
        }
    }

    /// <summary>Consigne l’identifiant de l’exécution lorsque sa finalisation échoue.</summary>
    [LoggerMessage(1, LogLevel.Error, "Impossible de terminer l'exécution {RunId}.")]
    private static partial void LogUnhandled(ILogger logger, Guid runId);

    /// <summary>Regroupe l’annulation et le signal de fin d’une exécution suivie.</summary>
    private sealed class ActiveRun(CancellationToken hostToken) : IDisposable
    {
        /// <summary>Source d’annulation liée à l’arrêt du service.</summary>
        private readonly CancellationTokenSource _cancellation = CancellationTokenSource.CreateLinkedTokenSource(hostToken);
        /// <summary>Sérialise les opérations d’annulation et de libération.</summary>
        private readonly Lock _gate = new();
        /// <summary>Indique que la source d’annulation ne peut plus être appelée.</summary>
        private bool _disposed;

        /// <summary>Jeton transmis au moteur pour interrompre l’exécution.</summary>
        public CancellationToken Token => _cancellation.Token;
        /// <summary>Signal qui permet à l’arrêt du service d’attendre le nettoyage du run.</summary>
        public TaskCompletionSource Completed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Demande l’annulation si la source est encore disponible.</summary>
        public void Cancel()
        {
            lock (_gate)
            {
                if (!_disposed)
                {
                    _cancellation.Cancel();
                }
            }
        }

        /// <summary>Libère la source d’annulation sous le même verrou que la demande d’arrêt.</summary>
        public void Dispose()
        {
            lock (_gate)
            {
                _disposed = true;
                _cancellation.Dispose();
            }
        }
    }
}
