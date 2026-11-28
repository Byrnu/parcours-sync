namespace ParcoursSync.Core.Domain;

/// <summary>Limite du lot et nom de son tableau JSON.</summary>
public sealed record BatchSettings
{
    /// <summary>Nombre maximal de lignes dans un appel groupé.</summary>
    public int Size { get; init; } = 500;

    /// <summary>Nom de la propriété qui contient le tableau de lignes.</summary>
    public string ItemsProperty { get; init; } = "items";
}
