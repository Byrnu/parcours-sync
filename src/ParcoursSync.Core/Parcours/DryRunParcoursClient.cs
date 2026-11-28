using ParcoursSync.Core.Domain;

namespace ParcoursSync.Core.Parcours;

/// <summary>Simule des réponses sans établir de connexion à la cible.</summary>
public sealed class DryRunParcoursClient : IParcoursClient
{
    /// <summary>Résultat synthétique d’un appel réussi en simulation.</summary>
    private static readonly ApiOutcome Simulated = new(ApiOutcomeKind.Unchanged);

    /// <summary>Simule une connexion réussie sans requête externe.</summary>
    public Task<ApiOutcome> TestConnectionAsync(TargetSettings target, CancellationToken cancellationToken) =>
        RespondAsync(cancellationToken);

    /// <summary>Retourne un résultat synthétique sans modifier la cible.</summary>
    public Task<ApiOutcome> SendAsync(TargetSettings target, ParcoursRequest request, CancellationToken cancellationToken) =>
        RespondAsync(cancellationToken);

    /// <summary>Produit un résultat synthétique pour chaque élément du lot.</summary>
    public Task<IReadOnlyList<ApiOutcome>> SendBatchAsync(
        TargetSettings target, ParcoursRequest request, int count, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<ApiOutcome>>(Enumerable.Repeat(Simulated, count).ToArray());
    }

    /// <summary>Respecte l’annulation avant de restituer le résultat synthétique.</summary>
    private static Task<ApiOutcome> RespondAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Simulated);
    }
}
