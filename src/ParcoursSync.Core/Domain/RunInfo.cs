namespace ParcoursSync.Core.Domain;

/// <summary>État et métadonnées publiques d'une exécution.</summary>
/// <param name="Id">Identifiant unique.</param>
/// <param name="ProjectId">Identifiant du projet associé.</param>
/// <param name="Trigger">Origine du déclenchement de l’exécution.</param>
/// <param name="Status">État courant ou terminal.</param>
/// <param name="IsFull">Indique que l’exécution renvoie aussi les lignes inchangées.</param>
/// <param name="IsDryRun">Indique que les écritures Parcours sont simulées.</param>
/// <param name="StartedAt">Instant de début.</param>
/// <param name="EndedAt">Instant de fin, lorsqu’il est connu.</param>
/// <param name="Error">Message publiable d’échec, lorsqu’il existe.</param>
/// <param name="Host">Machine associée à l’exécution.</param>
/// <param name="Version">Version de Parcours Sync associée à l’exécution.</param>
public sealed record RunInfo(
    Guid Id,
    Guid ProjectId,
    RunTrigger Trigger,
    RunStatus Status,
    bool IsFull,
    bool IsDryRun,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    string? Error,
    string Host,
    string Version);
