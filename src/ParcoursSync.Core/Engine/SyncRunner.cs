using ParcoursSync.Core.Configuration;
using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Parcours;
using ParcoursSync.Core.Sources;
using ParcoursSync.Core.Storage;

namespace ParcoursSync.Core.Engine;

/// <summary>Exécute les sets dans leur ordre avec un verrou persistant par projet.</summary>
public sealed class SyncRunner(
    ISyncStore store,
    IRowSource source,
    IParcoursClient client,
    TimeProvider clock,
    ExecutionSettings settings)
{
    /// <summary>Exécuteur partagé des sets qui applique les politiques de synchronisation.</summary>
    private readonly SetExecutor _executor = new(store, source, client, clock, settings);

    /// <summary>Réserve le projet et exécute ses sets dans l’ordre de la définition.</summary>
    public async Task<RunInfo> RunAsync(
        Project project, RunTrigger trigger, RunOptions options, IRunObserver? observer, CancellationToken cancellationToken)
    {
        var run = await ReserveAsync(project, trigger, options, cancellationToken);
        return await ExecuteAsync(project, run, options, observer, cancellationToken);
    }

    /// <summary>Crée l’exécution active et valide les éventuels identifiants de sets à exécuter.</summary>
    public async Task<RunInfo> ReserveAsync(
        Project project, RunTrigger trigger, RunOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(options);
        var errors = ProjectValidator.Validate(project).ToList();
        if (project.Id == Guid.Empty || project.Sets.Any(set => set is not null && set.Id == Guid.Empty))
        {
            errors.Add(new("$.id", "missing_identity", "Enregistrez le projet et ses sets avant de les exécuter."));
        }

        if (options.SetIds is not null && options.SetIds.Any(id => !project.Sets.Any(set => set?.Id == id)))
        {
            errors.Add(new("$.setIds", "unknown_set", "La sélection contient un set inconnu."));
        }

        if (errors.Count != 0)
        {
            throw new ProjectDefinitionException(errors);
        }

        var run = new RunInfo(Guid.NewGuid(), project.Id, trigger, RunStatus.Running, options.Full, options.DryRun,
            clock.GetUtcNow(), null, null, Environment.MachineName, typeof(SyncRunner).Assembly.GetName().Version?.ToString() ?? "1.0.0");
        await store.StartRunAsync(run, cancellationToken);
        return run;
    }

    /// <summary>Exécute une réservation existante et inscrit son état terminal dans le magasin.</summary>
    public async Task<RunInfo> ExecuteAsync(
        Project project, RunInfo run, RunOptions options, IRunObserver? observer, CancellationToken cancellationToken)
    {
        var status = RunStatus.Succeeded;
        string? failure = null;
        try
        {
            await PublishAsync(observer, new RunEvent("run-started", run), cancellationToken);
            for (var index = 0; index < project.Sets.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var definition = project.Sets[index];
                if (status == RunStatus.Failed || !definition.Enabled || options.SetIds?.Contains(definition.Id) == false)
                {
                    await SkipAsync(run, definition, index, observer, cancellationToken);
                    continue;
                }

                var result = await ExecuteSetAsync(project, run, definition, index, observer, cancellationToken);
                if (result.Cancelled)
                {
                    status = RunStatus.Cancelled;
                    failure = null;
                    break;
                }

                if (result.FailureMessage is not null)
                {
                    failure = result.FailureMessage;
                    status = result.Fatal || definition.StopOnError ? RunStatus.Failed : RunStatus.Partial;
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            status = RunStatus.Cancelled;
            failure = null;
        }
        catch (Exception caught) when (caught is not OutOfMemoryException)
        {
            status = RunStatus.Failed;
            failure = "Une erreur interne a interrompu l'exécution.";
        }

        var finished = run with { Status = status, EndedAt = clock.GetUtcNow(), Error = failure };
        await store.FinishRunAsync(run.Id, status, finished.EndedAt.Value, failure, CancellationToken.None);
        await PublishAsync(observer, new RunEvent("run-completed", finished), CancellationToken.None);
        return finished;
    }

    /// <summary>Enregistre le démarrage du set et délègue le traitement de ses lignes.</summary>
    private async Task<SetResult> ExecuteSetAsync(
        Project project, RunInfo run, SyncSet definition, int position, IRunObserver? observer, CancellationToken cancellationToken)
    {
        var initial = NewSet(run, definition, position) with { Status = SetRunStatus.Running, StartedAt = clock.GetUtcNow() };
        var execution = new SetExecution(definition, run, initial);
        await store.SaveSetRunAsync(initial, cancellationToken);
        SetResult result;
        try
        {
            await PublishAsync(observer, new RunEvent("set-started", run, initial), cancellationToken);
            result = await _executor.ExecuteAsync(project, execution, async (counters, token) =>
            {
                var updated = initial with { Counters = counters };
                await store.SaveSetRunAsync(updated, token);
                await PublishAsync(observer, new RunEvent("set-progress", run, updated), token);
            }, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await FinishSetAsync(initial, execution.Counters, SetRunStatus.Cancelled, null, run, observer);
            return new SetResult(execution.Counters, Cancelled: true);
        }
        catch (SourceUnavailableException)
        {
            result = new SetResult(execution.Counters, Fatal: true, FailureMessage: "Impossible de se connecter à la base source.");
        }
        catch (Exception error) when (error is SourceQueryException or SetPreparationException)
        {
            var code = error is SourceQueryException query ? query.Code : ((SetPreparationException)error).Code;
            await LogAsync(run, initial.Id, "error", $"Préparation du set refusée ({code}).", observer);
            result = new SetResult(execution.Counters, FailureMessage: "Impossible de préparer les lignes du set.");
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            result = new SetResult(execution.Counters, Fatal: true, FailureMessage: "Une erreur interne a interrompu le set.");
        }

        var status = result.FailureMessage is null ? SetRunStatus.Succeeded :
            result.Fatal || definition.StopOnError || result.Counters.Failed == 0 ? SetRunStatus.Failed : SetRunStatus.Partial;
        await FinishSetAsync(initial, result.Counters, status, result.FailureMessage, run, observer);
        return result;
    }

    /// <summary>Enregistre les compteurs et l’état terminal du set.</summary>
    private async Task FinishSetAsync(
        SetRunInfo set, SyncCounters counters, SetRunStatus status, string? message, RunInfo run, IRunObserver? observer)
    {
        var completed = set with { Status = status, Counters = counters, EndedAt = clock.GetUtcNow(), Error = message };
        await store.SaveSetRunAsync(completed, CancellationToken.None);
        await LogAsync(run, set.Id, message is null ? "info" : "error",
            message ?? $"Set terminé. Lignes lues : {counters.RowsRead}, nouvelles : {counters.New}, modifiées : {counters.Changed}, retirées : {counters.Removed}.",
            observer);
        await PublishAsync(observer, new RunEvent("set-completed", run, completed), CancellationToken.None);
    }

    /// <summary>Consigne les sets que la configuration ou une erreur précédente a écartés.</summary>
    private async Task SkipAsync(RunInfo run, SyncSet definition, int position, IRunObserver? observer, CancellationToken cancellationToken)
    {
        var skipped = NewSet(run, definition, position) with { Status = SetRunStatus.Skipped, EndedAt = clock.GetUtcNow() };
        await store.SaveSetRunAsync(skipped, cancellationToken);
        await PublishAsync(observer, new RunEvent("set-completed", run, skipped), cancellationToken);
    }

    /// <summary>Enregistre une entrée du journal et la transmet à l’observateur.</summary>
    private async Task LogAsync(RunInfo run, Guid setRunId, string level, string message, IRunObserver? observer)
    {
        var log = new RunLog(run.Id, setRunId, clock.GetUtcNow(), level, message);
        await store.AddLogAsync(log, CancellationToken.None);
        await PublishAsync(observer, new RunEvent("log", run, Log: log), CancellationToken.None);
    }

    /// <summary>Crée l’identité du traitement d’un set et conserve sa position dans l’exécution.</summary>
    private static SetRunInfo NewSet(RunInfo run, SyncSet definition, int position) => new(
        Guid.NewGuid(), run.Id, definition.Id, definition.Name, position, SetRunStatus.Pending, new SyncCounters(), null, null, null);

    /// <summary>Transmet l’événement de progression si l’hôte a fourni un observateur.</summary>
    private static Task PublishAsync(IRunObserver? observer, RunEvent message, CancellationToken cancellationToken) =>
        observer?.OnEventAsync(message, cancellationToken) ?? Task.CompletedTask;
}
