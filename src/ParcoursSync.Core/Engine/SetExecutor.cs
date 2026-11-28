using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Parcours;
using ParcoursSync.Core.Sources;
using ParcoursSync.Core.Storage;

namespace ParcoursSync.Core.Engine;

/// <summary>Applique les opérations d’un set et maintient son état dans le magasin.</summary>
internal sealed class SetExecutor(
    ISyncStore store,
    IRowSource source,
    IParcoursClient client,
    TimeProvider clock,
    ExecutionSettings settings)
{
    /// <summary>Nombre maximal d’opérations rassemblées dans une écriture du magasin.</summary>
    private const int StoreBatchSize = 500;
    /// <summary>Résultat synthétique qui compte une ligne inchangée sans appel HTTP.</summary>
    private static readonly ApiOutcome Skipped = new(ApiOutcomeKind.Unchanged);

    /// <summary>Prépare les lignes, applique les changements et traite les disparitions après lecture complète.</summary>
    public async Task<SetResult> ExecuteAsync(
        Project project,
        SetExecution execution,
        Func<SyncCounters, CancellationToken, Task> progress,
        CancellationToken cancellationToken)
    {
        await using var prepared = new PreparedSet(settings.WorkPath);
        await SetPreparation.FillAsync(prepared, source, project.Source, execution.Definition, cancellationToken);
        execution.Counters = execution.Counters with { RowsRead = prepared.Count };
        await progress(execution.Counters, cancellationToken);

        var destination = execution.Run.IsDryRun ? new DryRunParcoursClient() : client;
        var chunkSize = execution.Definition.Mode == SyncMode.Batch
            ? execution.Definition.Batch?.Size ?? StoreBatchSize
            : StoreBatchSize;
        var chunk = new List<PreparedRow>(chunkSize);
        await foreach (var row in prepared.ReadAsync(cancellationToken))
        {
            chunk.Add(row);
            if (chunk.Count == chunkSize)
            {
                await SendChunkAsync(project.Target, execution, destination, chunk, cancellationToken);
                await progress(execution.Counters, cancellationToken);
                chunk.Clear();
                if (execution.Stop)
                {
                    return Result(execution);
                }
            }
        }

        if (chunk.Count != 0)
        {
            await SendChunkAsync(project.Target, execution, destination, chunk, cancellationToken);
            await progress(execution.Counters, cancellationToken);
        }

        if (!execution.Stop)
        {
            await ProcessMissingAsync(project.Target, execution, destination, prepared, progress, cancellationToken);
        }

        return Result(execution);
    }

    /// <summary>Envoie une partie des lignes préparées et associe les résultats reçus à leur position.</summary>
    private async Task SendChunkAsync(
        TargetSettings target, SetExecution execution, IParcoursClient destination,
        List<PreparedRow> chunk, CancellationToken cancellationToken)
    {
        var keys = chunk.Select(row => row.Key).ToArray();
        var known = await store.ReadRowsAsync(execution.Run.ProjectId, execution.Definition.Id,
            keys, execution.Definition.StoreValues, cancellationToken);
        var mutations = new List<RowMutation>(chunk.Count);
        var pending = new List<PendingRow>(chunk.Count);
        try
        {
            foreach (var row in chunk)
            {
                var previous = known.GetValueOrDefault(row.Key);
                var classification = ChangeDetector.Classify(row.Fingerprint, previous?.Fingerprint, execution.Run.IsFull);
                if (classification.Type == ChangeType.Unchanged)
                {
                    execution.Record(ChangeType.Unchanged, Skipped);
                    mutations.Add(new RowMutation(row.Key, Seen: true));
                    continue;
                }

                var candidate = new PendingRow(row, previous, classification);
                if (row.Request is null)
                {
                    mutations.Add(Complete(execution, candidate, new ApiOutcome(ApiOutcomeKind.Rejected, Code: row.ErrorCode,
                        Message: "La ligne ne permet pas de construire l'appel Parcours.")));
                }
                else if (execution.Definition.Mode == SyncMode.Batch)
                {
                    pending.Add(candidate);
                }
                else
                {
                    var outcome = await destination.SendAsync(target, row.Request, cancellationToken);
                    mutations.Add(Complete(execution, candidate, outcome));
                }

                if (execution.Stop)
                {
                    break;
                }
            }

            if (pending.Count != 0)
            {
                var batch = RequestRenderer.RenderBatch(execution.Definition,
                    pending.Select(item => item.Prepared.Request!.Body!.Value).ToArray());
                var outcomes = await destination.SendBatchAsync(target, batch, pending.Count, cancellationToken);
                if (outcomes.Count != pending.Count)
                {
                    var malformed = new ApiOutcome(ApiOutcomeKind.Failed, Code: "batch_invalid_response",
                        Message: "La réponse du lot est incomplète ou invalide.");
                    outcomes = Enumerable.Repeat(malformed, pending.Count).ToArray();
                }

                for (var index = 0; index < pending.Count; index++)
                {
                    mutations.Add(Complete(execution, pending[index], outcomes[index]));
                }
            }
        }
        finally
        {
            await SaveAsync(execution, mutations);
        }
    }

    /// <summary>Construit la mutation à conserver après le résultat reçu de Parcours.</summary>
    private static RowMutation Complete(SetExecution execution, PendingRow pending, ApiOutcome outcome)
    {
        var row = pending.Prepared;
        var classification = pending.Classification;
        execution.Record(classification.Type, outcome);
        var keepValues = execution.Definition.StoreValues && outcome.IsSuccess;
        var history = new RowChangeInfo(row.Key, outcome.IsSuccess ? classification.Type : ChangeType.Failed,
            classification.Columns, outcome.HttpStatus, outcome.Code, outcome.Message, outcome.Attempts,
            keepValues ? pending.Previous?.Values : null,
            keepValues ? row.Request?.Body?.GetRawText() : null);
        return new RowMutation(row.Key, Seen: true, Synced: outcome.IsSuccess ? row.Fingerprint : null,
            DeletePath: row.DeletePath, Change: history);
    }

    /// <summary>Parcourt les clés absentes sans traiter celles qui étaient déjà signalées.</summary>
    private async Task ProcessMissingAsync(
        TargetSettings target,
        SetExecution execution,
        IParcoursClient destination,
        PreparedSet prepared,
        Func<SyncCounters, CancellationToken, Task> progress,
        CancellationToken cancellationToken)
    {
        string? cursor = null;
        while (!execution.Stop)
        {
            var previous = await store.ReadMissingAsync(execution.Run.ProjectId, execution.Definition.Id,
                execution.Run.Id, cursor, StoreBatchSize, cancellationToken);
            if (previous.Count == 0)
            {
                return;
            }

            cursor = previous[^1].KeyHash;
            var mutations = new List<RowMutation>(previous.Count);
            try
            {
                foreach (var row in previous)
                {
                    if (prepared.Contains(row.Key))
                    {
                        continue;
                    }

                    var mutation = await RemoveAsync(target, execution, destination, row, cancellationToken);
                    mutations.Add(mutation);
                    if (execution.Stop)
                    {
                        break;
                    }
                }
            }
            finally
            {
                await SaveAsync(execution, mutations);
            }

            if (mutations.Count != 0)
            {
                await progress(execution.Counters, cancellationToken);
            }
        }
    }

    /// <summary>Applique la politique de disparition avant de mettre à jour l’état correspondant.</summary>
    private static async Task<RowMutation> RemoveAsync(
        TargetSettings target, SetExecution execution, IParcoursClient destination,
        StoredRowState row, CancellationToken cancellationToken)
    {
        var delete = execution.Definition.OnMissing == MissingBehavior.Delete;
        var outcome = delete
            ? row.DeletePath is { } path
                ? await destination.SendAsync(target, new ParcoursRequest("DELETE", path), cancellationToken)
                : new ApiOutcome(ApiOutcomeKind.Rejected, Code: "delete_path_missing",
                    Message: "Aucun chemin de suppression n'est disponible.")
            : Skipped;
        execution.Record(ChangeType.Removed, outcome);
        var history = new RowChangeInfo(row.Key, outcome.IsSuccess ? ChangeType.Removed : ChangeType.Failed, [],
            outcome.HttpStatus, outcome.Code, outcome.Message, outcome.Attempts,
            execution.Definition.StoreValues ? row.Values : null);
        return new RowMutation(row.Key, DeleteState: delete && outcome.IsSuccess, Change: history, RecordMissing: !delete);
    }

    /// <summary>Enregistre les mutations du lot et publie la progression.</summary>
    private Task SaveAsync(SetExecution execution, List<RowMutation> mutations) => mutations.Count == 0
        ? Task.CompletedTask
        : store.ApplyRowsAsync(execution.Run, execution.Definition.Id, execution.SetRun.Id, mutations,
            clock.GetUtcNow(), CancellationToken.None);

    /// <summary>Construit le bilan final du set à partir des compteurs et de l’état d’arrêt.</summary>
    private static SetResult Result(SetExecution execution) => new(execution.Counters, execution.Fatal,
        execution.LastFailure is { } failure ? failure.Message ?? "Le set contient des lignes en erreur." : null);
}
