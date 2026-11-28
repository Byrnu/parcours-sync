namespace ParcoursSync.Core.Domain;

/// <summary>Connexion de lecture et délai de la source.</summary>
public sealed record SourceSettings
{
    /// <summary>Chaîne de connexion ou référence de variable d’environnement résolue à l’ouverture.</summary>
    public string ConnectionString { get; init; } = string.Empty;

    /// <summary>Délai maximal d’une commande de lecture, en secondes.</summary>
    public int CommandTimeoutSeconds { get; init; } = 300;

    /// <summary>Retourne le nom du type pour protéger la chaîne de connexion.</summary>
    public override string ToString() => nameof(SourceSettings);
}
