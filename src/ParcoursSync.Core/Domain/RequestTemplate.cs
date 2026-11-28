namespace ParcoursSync.Core.Domain;

/// <summary>Construction de l'appel d'écriture à partir des colonnes.</summary>
public sealed record RequestTemplate
{
    /// <summary>Verbe HTTP de l’opération envoyée à Parcours.</summary>
    public string Method { get; init; } = "PUT";

    /// <summary>Chemin relatif sous l’API v1. Les marqueurs entre accolades désignent les colonnes source.</summary>
    public string Path { get; init; } = string.Empty;

    /// <summary>Colonnes à retirer du corps, par exemple celles qui servent uniquement dans le chemin.</summary>
    public IReadOnlyList<string> BodyExclude { get; init; } = [];

    /// <summary>Colonnes textuelles dont le contenu doit former une valeur JSON.</summary>
    public IReadOnlyList<string> JsonColumns { get; init; } = [];

    /// <summary>Règle appliquée aux colonnes nulles lors du rendu.</summary>
    public NullHandling NullHandling { get; init; }

    /// <summary>Inclut la première colonne dans le corps JSON lorsqu’elle est utile à l’API.</summary>
    public bool IdInBody { get; init; }
}
