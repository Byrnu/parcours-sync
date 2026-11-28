namespace ParcoursSync.Core.Parcours;

/// <summary>Classement d'un résultat de Parcours.</summary>
public enum ApiOutcomeKind
{
    /// <summary>La cible a créé la ressource demandée.</summary>
    Created,
    /// <summary>La cible a modifié la ressource demandée.</summary>
    Updated,
    /// <summary>La cible a confirmé l’état sans appliquer de changement.</summary>
    Unchanged,
    /// <summary>La cible a refusé la requête pour ses données ou sa ressource.</summary>
    Rejected,
    /// <summary>L’opération n’a pas abouti et peut être rejouée selon la politique du run.</summary>
    Failed,
    /// <summary>L’échec empêche de continuer à utiliser l’API pendant cette exécution.</summary>
    Fatal,
}
