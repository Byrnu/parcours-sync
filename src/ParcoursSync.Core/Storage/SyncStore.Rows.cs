using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Engine;

namespace ParcoursSync.Core.Storage;

// Lectures et mutations des états et des changements de ligne.
public sealed partial class SyncStore
{
    /// <summary>Recherche les empreintes et les valeurs demandées pour des clés connues.</summary>
    public async Task<IReadOnlyDictionary<string, StoredRowState>> ReadRowsAsync(
        Guid projectId, Guid setId, IReadOnlyList<string> keys, bool includeValues, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(keys);
        var hashes = keys.Select(HashKey).Distinct().ToArray();
        await using var database = factory.CreateContext();
        var result = await database.RowStates.AsNoTracking()
            .Where(row => row.ProjectId == projectId && row.SetId == setId && hashes.Contains(row.KeyHash))
            .ToListAsync(cancellationToken);
        return result.ToDictionary(row => row.RowKey, row => Map(row, includeValues), StringComparer.Ordinal);
    }

    /// <summary>Parcourt par empreinte les clés non vues dont la disparition reste à enregistrer.</summary>
    public async Task<IReadOnlyList<StoredRowState>> ReadMissingAsync(
        Guid projectId, Guid setId, Guid runId, string? afterKeyHash, int take, CancellationToken cancellationToken)
    {
        await using var database = factory.CreateContext();
        var query = database.RowStates.AsNoTracking()
            .Where(row => row.ProjectId == projectId && row.SetId == setId && row.LastSeenRunId != runId && !row.MissingRecorded);
        if (afterKeyHash is not null)
        {
            // EF traduit la comparaison selon le même classement que le tri sur l'empreinte hexadécimale.
#pragma warning disable CA1309
            query = query.Where(row => string.Compare(row.KeyHash, afterKeyHash) > 0);
#pragma warning restore CA1309
        }

        var rows = await query.OrderBy(row => row.KeyHash).Take(take).ToListAsync(cancellationToken);
        return rows.Select(row => Map(row, includeValues: true)).ToArray();
    }

    /// <summary>Écrit les mutations et l’historique. En simulation, seul l’historique est modifié.</summary>
    public async Task ApplyRowsAsync(
        RunInfo run, Guid setId, Guid setRunId, IReadOnlyList<RowMutation> changes, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(changes);
        await using var database = factory.CreateContext();
        var existing = new Dictionary<string, RowStateEntity>(StringComparer.Ordinal);
        if (!run.IsDryRun)
        {
            var keys = changes.Select(change => HashKey(change.Key)).ToArray();
            existing = await database.RowStates
                .Where(row => row.ProjectId == run.ProjectId && row.SetId == setId && keys.Contains(row.KeyHash))
                .ToDictionaryAsync(row => row.KeyHash, StringComparer.Ordinal, cancellationToken);
        }

        foreach (var mutation in changes)
        {
            if (!run.IsDryRun)
            {
                ApplyState(database, run, setId, mutation, existing, at);
            }

            if (mutation.Change is { ChangeType: not ChangeType.Unchanged } change)
            {
                database.RowChanges.Add(new RowChangeEntity
                {
                    RunId = run.Id,
                    SetRunId = setRunId,
                    RowKey = mutation.Key,
                    Kind = change.ChangeType,
                    ChangedColumns = JsonSerializer.Serialize(change.ChangedColumns),
                    HttpStatus = change.HttpStatus,
                    ErrorCode = change.ErrorCode,
                    ErrorMessage = change.ErrorMessage,
                    Attempts = change.Attempts,
                    Before = ProtectOptional(change.Before),
                    After = ProtectOptional(change.After),
                });
            }
        }

        await database.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Applique une suppression, une empreinte synchronisée ou un marqueur d’observation à l’état persistant.</summary>
    private void ApplyState(
        SyncDbContext database,
        RunInfo run,
        Guid setId,
        RowMutation mutation,
        Dictionary<string, RowStateEntity> existing,
        DateTimeOffset at)
    {
        var hash = HashKey(mutation.Key);
        existing.TryGetValue(hash, out var state);
        if (state is not null && !string.Equals(state.RowKey, mutation.Key, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Deux clés distinctes partagent l'identifiant du magasin.");
        }

        if (mutation.DeleteState)
        {
            if (state is not null)
            {
                database.RowStates.Remove(state);
                existing.Remove(hash);
            }

            return;
        }

        if (mutation.Synced is { } fingerprint)
        {
            if (state is null)
            {
                state = new RowStateEntity
                {
                    ProjectId = run.ProjectId,
                    SetId = setId,
                    KeyHash = hash,
                    RowKey = mutation.Key,
                    RowHash = fingerprint.RowHash,
                    ShapeHash = fingerprint.ShapeHash,
                    ColumnHashes = JsonSerializer.Serialize(fingerprint.ColumnHashes),
                };
                existing.Add(hash, state);
                database.RowStates.Add(state);
            }
            else
            {
                state.RowHash = fingerprint.RowHash;
                state.ShapeHash = fingerprint.ShapeHash;
                state.ColumnHashes = JsonSerializer.Serialize(fingerprint.ColumnHashes);
            }

            state.SyncedTicks = at.UtcTicks;
            state.DeletePath = mutation.DeletePath;
            state.ProtectedValues = ProtectOptional(mutation.Change?.After);
        }

        if (state is not null && mutation.Seen)
        {
            state.LastSeenRunId = run.Id;
            state.MissingRecorded = false;
        }
        else if (state is not null && mutation.RecordMissing)
        {
            state.MissingRecorded = true;
        }
    }

    /// <summary>Projette l’entité persistée vers le contrat utilisé par le moteur et les hôtes.</summary>
    private StoredRowState Map(RowStateEntity row, bool includeValues) => new(
        row.RowKey,
        row.KeyHash,
        new RowFingerprint(row.RowHash, row.ShapeHash, JsonSerializer.Deserialize<Dictionary<string, string>>(row.ColumnHashes)!),
        row.DeletePath,
        row.LastSeenRunId,
        At(row.SyncedTicks),
        includeValues ? UnprotectOptional(row.ProtectedValues) : null);

    /// <summary>Protège une valeur d’historique lorsqu’elle a été fournie.</summary>
    private string? ProtectOptional(string? value) => value is null ? null : protector.Protect(value);

    /// <summary>Récupère une valeur d’historique lorsqu’elle a été conservée.</summary>
    private string? UnprotectOptional(string? value) => value is null ? null : protector.Unprotect(value);

    /// <summary>Produit une empreinte hexadécimale stable pour indexer une clé de ligne.</summary>
    private static string HashKey(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
}
