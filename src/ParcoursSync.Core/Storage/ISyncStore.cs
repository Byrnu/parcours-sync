using ParcoursSync.Core.Domain;

namespace ParcoursSync.Core.Storage;

/// <summary>Opérations de persistance nécessaires au moteur.</summary>
public interface ISyncStore
{
    /// <summary>Réserve le projet et inscrit une exécution active avant tout traitement.</summary>
    Task StartRunAsync(RunInfo run, CancellationToken cancellationToken);

    /// <summary>Écrit l’état final et l’heure de fin, ce qui libère la réservation du projet.</summary>
    Task FinishRunAsync(Guid id, RunStatus status, DateTimeOffset at, string? failureMessage, CancellationToken cancellationToken);

    /// <summary>Crée ou met à jour le bilan d’un set d’exécution identifié.</summary>
    Task SaveSetRunAsync(SetRunInfo run, CancellationToken cancellationToken);

    /// <summary>Charge les derniers états connus de la sélection de clés.</summary>
    Task<IReadOnlyDictionary<string, StoredRowState>> ReadRowsAsync(
        Guid projectId, Guid setId, IReadOnlyList<string> keys, bool includeValues, CancellationToken cancellationToken);

    /// <summary>Parcourt par curseur les états dont la clé n’a pas été vue pendant cette exécution.</summary>
    Task<IReadOnlyList<StoredRowState>> ReadMissingAsync(
        Guid projectId, Guid setId, Guid runId, string? afterKeyHash, int take, CancellationToken cancellationToken);

    /// <summary>Persiste les mutations et l’historique de ligne dans une même écriture.</summary>
    Task ApplyRowsAsync(
        RunInfo run, Guid setId, Guid setRunId, IReadOnlyList<RowMutation> changes, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>Ajoute un événement au journal d’exécution.</summary>
    Task AddLogAsync(RunLog log, CancellationToken cancellationToken);
}
