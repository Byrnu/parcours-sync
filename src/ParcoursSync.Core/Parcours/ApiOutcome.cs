namespace ParcoursSync.Core.Parcours;

/// <summary>Résultat d'un appel avec code et message utilisables dans l'historique.</summary>
/// <param name="Kind">Classification métier de la réponse HTTP.</param>
/// <param name="HttpStatus">Statut HTTP reçu, si connu.</param>
/// <param name="Code">Code technique publiable, lorsqu’il est disponible.</param>
/// <param name="Message">Message publiable, lorsqu’il est disponible.</param>
/// <param name="Attempts">Nombre de tentatives d’envoi.</param>
public sealed record ApiOutcome(
    ApiOutcomeKind Kind,
    int? HttpStatus = null,
    string? Code = null,
    string? Message = null,
    int Attempts = 0)
{
    /// <summary>Indique que l’opération a réussi ou que la ressource était déjà conforme.</summary>
    public bool IsSuccess => Kind is ApiOutcomeKind.Created or ApiOutcomeKind.Updated or ApiOutcomeKind.Unchanged;

    /// <summary>Indique que l’exécution doit s’arrêter en raison d’un défaut de connexion ou de contrat.</summary>
    public bool IsFatal => Kind == ApiOutcomeKind.Fatal;
}
