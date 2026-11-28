using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;

namespace ParcoursSync.Core.Security;

/// <summary>Chiffrement avec un trousseau conservé dans le dossier de données.</summary>
public sealed class LocalSecretProtector(IDataProtectionProvider provider) : ISecretProtector
{
    /// <summary>Protecteur attaché au périmètre de stockage de Parcours Sync.</summary>
    private readonly IDataProtector _protector = provider.CreateProtector("ParcoursSync.Storage.v1");

    /// <summary>Protège une valeur avec le trousseau de clés de l’hôte.</summary>
    public string Protect(string value) => _protector.Protect(value);

    /// <summary>Déchiffre une valeur protégée avec le même trousseau.</summary>
    public string Unprotect(string value) => _protector.Unprotect(value);

    /// <summary>Configure le trousseau persistant utilisé pour relire les secrets après redémarrage.</summary>
    public static void Configure(IServiceCollection services, string keysPath)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(keysPath);
        services.AddDataProtection()
            .SetApplicationName("ParcoursSync")
            .PersistKeysToFileSystem(new DirectoryInfo(keysPath));
        services.AddSingleton<ISecretProtector, LocalSecretProtector>();
    }
}
