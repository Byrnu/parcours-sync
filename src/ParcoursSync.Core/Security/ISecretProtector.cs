namespace ParcoursSync.Core.Security;

/// <summary>Protection des secrets persistés par les hôtes.</summary>
public interface ISecretProtector
{
    /// <summary>Protège une valeur avant son écriture dans le magasin.</summary>
    string Protect(string value);
    /// <summary>Récupère la valeur protégée pour un usage autorisé.</summary>
    string Unprotect(string value);
}
