namespace ParcoursSync.Core.Domain;

/// <summary>Appel à rendre et conserver après un envoi réussi.</summary>
public sealed record DeleteRequestTemplate
{
    /// <summary>Verbe HTTP utilisé pour la suppression.</summary>
    public string Method { get; init; } = "DELETE";

    /// <summary>Chemin dont les paramètres sont résolus à partir de la dernière ligne synchronisée.</summary>
    public string Path { get; init; } = string.Empty;
}
