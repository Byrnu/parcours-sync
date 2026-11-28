using ParcoursSync.Core.Engine;

namespace ParcoursSync.Core.Storage;

/// <summary>Dernier état envoyé et suivi de la présence dans la source.</summary>
/// <param name="Key">Clé de ligne issue de la première colonne.</param>
/// <param name="KeyHash">Empreinte de clé utilisée pour l’index et la pagination des disparitions.</param>
/// <param name="Fingerprint">Empreintes de la ligne et de son schéma.</param>
/// <param name="DeletePath">Chemin de suppression résolu, lorsqu’il a été conservé.</param>
/// <param name="LastSeenRunId">Dernière exécution qui a observé cette clé.</param>
/// <param name="SyncedAt">Instant de la dernière synchronisation confirmée.</param>
/// <param name="Values">Image de la ligne précédemment conservée et relue, si disponible.</param>
public sealed record StoredRowState(
    string Key,
    string KeyHash,
    RowFingerprint Fingerprint,
    string? DeletePath,
    Guid LastSeenRunId,
    DateTimeOffset SyncedAt,
    string? Values)
{
    /// <summary>Retourne le nom du type pour préserver les données de ligne dans les diagnostics.</summary>
    public override string ToString() => nameof(StoredRowState);
}
