namespace ParcoursSync.Core.Storage;

/// <summary>Définition de projet persistée avec les clés utiles à la recherche par nom.</summary>
internal sealed class ProjectEntity
{
    /// <summary>Identifiant du document persisté.</summary>
    public Guid Id { get; set; }
    /// <summary>Nom visible enregistré avec la ligne.</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>Nom normalisé utilisé pour appliquer l’unicité indépendamment de la casse.</summary>
    public string NameKey { get; set; } = string.Empty;
    /// <summary>Autorisation du déclenchement planifié.</summary>
    public bool Enabled { get; set; }
    /// <summary>Expression CRON conservée avec la définition.</summary>
    public string? Cron { get; set; }
    /// <summary>Fuseau utilisé pour évaluer l’expression CRON.</summary>
    public string? TimeZone { get; set; }
    /// <summary>Définition sérialisée dont les secrets sont protégés.</summary>
    public string Definition { get; set; } = string.Empty;
    /// <summary>Version de définition enregistrée dans le magasin.</summary>
    public int Version { get; set; }
    /// <summary>Instant UTC de création conservé en ticks.</summary>
    public long CreatedTicks { get; set; }
    /// <summary>Dernière modification UTC conservée en ticks.</summary>
    public long UpdatedTicks { get; set; }
}
