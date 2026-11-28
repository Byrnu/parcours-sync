namespace ParcoursSync.Core.Storage;

/// <summary>Fournisseur du magasin d'état.</summary>
public enum StorageProvider
{
    /// <summary>Magasin local sur SQLite.</summary>
    Sqlite,
    /// <summary>Magasin partagé sur SQL Server.</summary>
    SqlServer,
}
