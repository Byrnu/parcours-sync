using System.Text.RegularExpressions;

namespace ParcoursSync.Core.Security;

/// <summary>Résout les références d'environnement à la frontière de l'exécution.</summary>
public static partial class SecretReference
{
    /// <summary>Marqueur public d’un secret configuré affiché à la place de la valeur.</summary>
    public const string Mask = "••••";

    /// <summary>Résout une référence de variable d’environnement lors de l’utilisation du secret.</summary>
    public static string Resolve(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return ReferencePattern().Replace(text, match =>
            Environment.GetEnvironmentVariable(match.Groups[1].Value) ??
            throw new InvalidOperationException("Une variable de configuration requise est absente."));
    }

    /// <summary>Préserve les références exportables et retire les valeurs directes.</summary>
    public static string Export(string value) =>
        ReferencePattern().Match(value) is { Success: true, Index: 0 } match && match.Length == value.Length
            ? value
            : string.Empty;

    /// <summary>Reconnaît une référence composée exclusivement d’un nom de variable d’environnement.</summary>
    [GeneratedRegex(@"\$\{([a-zA-Z_][a-zA-Z0-9_]*)\}", RegexOptions.CultureInvariant)]
    private static partial Regex ReferencePattern();
}
