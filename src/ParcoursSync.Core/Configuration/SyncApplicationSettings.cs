namespace ParcoursSync.Core.Configuration;

/// <summary>Configuration partagée du magasin et des fichiers locaux.</summary>
/// <param name="DataPath">Dossier de données de l’hôte.</param>
/// <param name="ConnectionString">Chaîne explicite du magasin. Sans valeur, l’hôte utilise SQLite dans le dossier de données.</param>
/// <param name="KeysPath">Dossier du trousseau de clés, si configuré.</param>
/// <param name="BasePath">Répertoire à partir duquel interpréter les chemins relatifs, si configuré.</param>
public sealed record SyncApplicationSettings(
    string DataPath,
    string? ConnectionString = null,
    string? KeysPath = null,
    string? BasePath = null);
