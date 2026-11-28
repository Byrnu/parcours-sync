namespace ParcoursSync.Core.Domain;

/// <summary>État et compteurs d'un set exécuté.</summary>
/// <param name="Id">Identifiant unique.</param>
/// <param name="RunId">Identifiant de l’exécution parente.</param>
/// <param name="SetId">Identifiant du set dans sa définition.</param>
/// <param name="Name">Nom visible.</param>
/// <param name="Position">Ordre du set dans la définition lors de l’exécution.</param>
/// <param name="Status">État courant ou terminal du traitement du set.</param>
/// <param name="Counters">Compteurs cumulés du traitement.</param>
/// <param name="StartedAt">Instant de début.</param>
/// <param name="EndedAt">Instant de fin, lorsqu’il est connu.</param>
/// <param name="Error">Message publiable d’échec, lorsqu’il existe.</param>
public sealed record SetRunInfo(
    Guid Id,
    Guid RunId,
    Guid SetId,
    string Name,
    int Position,
    SetRunStatus Status,
    SyncCounters Counters,
    DateTimeOffset? StartedAt,
    DateTimeOffset? EndedAt,
    string? Error);
