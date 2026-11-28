namespace ParcoursSync.Core.Domain;

/// <summary>Entrée de journal structurée sans valeur de ligne.</summary>
/// <param name="RunId">Identifiant de l’exécution parente.</param>
/// <param name="SetRunId">Identifiant du traitement de set, lorsqu’il est connu.</param>
/// <param name="At">Instant de journalisation.</param>
/// <param name="Level">Niveau du message utilisé pour filtrer le journal.</param>
/// <param name="Message">Texte publiable de l’événement.</param>
public sealed record RunLog(Guid RunId, Guid? SetRunId, DateTimeOffset At, string Level, string Message);
