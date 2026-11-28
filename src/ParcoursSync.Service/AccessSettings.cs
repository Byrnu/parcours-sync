namespace ParcoursSync.Service;

/// <summary>Configuration du service qui décide des adresses d’écoute et du mode d’authentification.</summary>
/// <param name="Entra">Active l’authentification Microsoft Entra ID.</param>
/// <param name="AllowRemote">Autorise explicitement l’accès distant sans Entra.</param>
/// <param name="Urls">Adresses d’écoute configurées pour l’hôte HTTP.</param>
/// <param name="IdentityOrigin">Origine du fournisseur d’identité utilisée par la politique de sécurité, si configurée.</param>
internal sealed record AccessSettings(bool Entra, bool AllowRemote, string Urls, string? IdentityOrigin)
{
    /// <summary>Rôle de service qui autorise les opérations d’administration.</summary>
    public const string Admin = "ParcoursSync.Admin";
    /// <summary>Rôle de service qui autorise la consultation.</summary>
    public const string Reader = "ParcoursSync.Reader";

    /// <summary>Construit les règles d’accès à partir de la configuration de l’écoute et d’Entra.</summary>
    public static AccessSettings Read(IConfiguration config)
    {
        var enabled = config.GetValue<bool>("Authentication:Entra:Enabled");
        var allowRemote = config.GetValue<bool>("Server:AllowAnonymousRemote");
        var urls = config["urls"] ?? config["Server:Urls"] ?? "http://127.0.0.1:5280";
        if (!enabled && !allowRemote &&
            (urls.Split(';', StringSplitOptions.RemoveEmptyEntries).Any(url =>
                !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var address) || !address.IsLoopback)
             || config.GetSection("Kestrel:Endpoints").GetChildren().Any()))
        {
            throw new InvalidOperationException("Le service sans authentification doit écouter uniquement sur la machine locale.");
        }

        var instance = config["Authentication:Entra:Instance"] ?? "https://login.microsoftonline.com";
        var identityOrigin = enabled && Uri.TryCreate(instance, UriKind.Absolute, out var authority) &&
            authority.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(authority.UserInfo)
            ? authority.GetLeftPart(UriPartial.Authority)
            : null;
        return new AccessSettings(enabled, allowRemote, urls, identityOrigin);
    }
}
