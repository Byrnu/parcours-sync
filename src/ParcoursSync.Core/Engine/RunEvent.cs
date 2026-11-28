using ParcoursSync.Core.Domain;

namespace ParcoursSync.Core.Engine;

/// <summary>Progression envoyée aux observateurs d'une exécution.</summary>
/// <param name="Kind">Nom d’événement utilisé par les abonnés à la progression.</param>
/// <param name="Run">État connu de l’exécution au moment de l’événement.</param>
/// <param name="Set">Traitement de set concerné, selon le type d’événement.</param>
/// <param name="Log">Entrée de journal concernée, selon le type d’événement.</param>
public sealed record RunEvent(string Kind, RunInfo Run, SetRunInfo? Set = null, RunLog? Log = null);
