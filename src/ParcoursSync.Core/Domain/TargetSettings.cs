namespace ParcoursSync.Core.Domain;

/// <summary>Paramètres de la cible Parcours.</summary>
public sealed record TargetSettings
{
    /// <summary>Origine HTTP ou HTTPS de l’instance Parcours.</summary>
    public string BaseUrl { get; init; } = string.Empty;

    /// <summary>Clé Bearer ou référence de variable d’environnement résolue au moment de l’appel.</summary>
    public string ApiKey { get; init; } = string.Empty;

    /// <summary>Débit maximal demandé pour cette origine.</summary>
    public int RequestsPerMinute { get; init; } = 500;

    /// <summary>Retourne le nom du type pour protéger la clé et les paramètres de la cible.</summary>
    public override string ToString() => nameof(TargetSettings);
}
