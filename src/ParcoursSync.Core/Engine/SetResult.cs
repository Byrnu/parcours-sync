using ParcoursSync.Core.Domain;

namespace ParcoursSync.Core.Engine;

/// <summary>Résultat du traitement d’un set transmis au moteur du projet.</summary>
/// <param name="Counters">Compteurs cumulés du traitement.</param>
/// <param name="Fatal">Indique si l’échec empêche le traitement du reste du projet.</param>
/// <param name="FailureMessage">Résumé du dernier échec, si disponible.</param>
/// <param name="Cancelled">Indique que le set a été interrompu par l’annulation du projet.</param>
internal sealed record SetResult(SyncCounters Counters, bool Fatal = false, string? FailureMessage = null, bool Cancelled = false);
