namespace ParcoursSync.Core.Domain;

/// <summary>Granularité des appels pour un set.</summary>
public enum SyncMode
{
    /// <summary>Envoie une opération HTTP par ligne à synchroniser.</summary>
    Row,
    /// <summary>Regroupe plusieurs lignes dans un même corps JSON.</summary>
    Batch,
}
