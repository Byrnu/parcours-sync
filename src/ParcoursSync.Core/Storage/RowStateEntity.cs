namespace ParcoursSync.Core.Storage;

/// <summary>Dernier état synchronisé d’une clé, utilisé pour la comparaison et les disparitions.</summary>
internal sealed class RowStateEntity
{
    /// <summary>Identifiant du projet qui possède cet état.</summary>
    public Guid ProjectId { get; set; }
    /// <summary>Identifiant stable du set dans sa définition.</summary>
    public Guid SetId { get; set; }
    /// <summary>Empreinte de la clé utilisée dans l’index du magasin.</summary>
    public required string KeyHash { get; set; }
    /// <summary>Clé issue de la première colonne.</summary>
    public required string RowKey { get; set; }
    /// <summary>Empreinte de la dernière ligne synchronisée.</summary>
    public required string RowHash { get; set; }
    /// <summary>Empreinte de la structure des colonnes de la ligne.</summary>
    public required string ShapeHash { get; set; }
    /// <summary>Empreintes sérialisées des colonnes utilisées pour expliquer les changements.</summary>
    public required string ColumnHashes { get; set; }
    /// <summary>Chemin de suppression rendu lors de la dernière synchronisation.</summary>
    public string? DeletePath { get; set; }
    /// <summary>Dernière exécution qui a observé cette clé dans la source.</summary>
    public Guid LastSeenRunId { get; set; }
    /// <summary>Indique que cette disparition a déjà été inscrite dans l’historique.</summary>
    public bool MissingRecorded { get; set; }
    /// <summary>Dernière synchronisation réussie, en ticks UTC.</summary>
    public long SyncedTicks { get; set; }
    /// <summary>Valeurs de la ligne conservées sous forme protégée lorsque configuré.</summary>
    public string? ProtectedValues { get; set; }
}
