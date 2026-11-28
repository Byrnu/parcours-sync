using ParcoursSync.Core.Domain;

namespace ParcoursSync.Core.Parcours;

/// <summary>Écritures unitaires ou groupées et validation de la connexion.</summary>
public interface IParcoursClient
{
    /// <summary>Vérifie le contrat public et l’accès authentifié à l’instance cible.</summary>
    Task<ApiOutcome> TestConnectionAsync(TargetSettings target, CancellationToken cancellationToken);

    /// <summary>Envoie l’opération demandée et traduit la réponse en résultat métier.</summary>
    Task<ApiOutcome> SendAsync(TargetSettings target, ParcoursRequest request, CancellationToken cancellationToken);

    /// <summary>Envoie le lot et retourne un résultat pour chaque élément dans l’ordre d’entrée.</summary>
    Task<IReadOnlyList<ApiOutcome>> SendBatchAsync(
        TargetSettings target, ParcoursRequest request, int count, CancellationToken cancellationToken);
}
