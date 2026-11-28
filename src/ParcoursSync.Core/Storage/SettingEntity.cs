namespace ParcoursSync.Core.Storage;

/// <summary>Paramètre du service conservé dans le magasin.</summary>
internal sealed class SettingEntity
{
    /// <summary>Nom stable du paramètre.</summary>
    public required string Key { get; set; }
    /// <summary>Valeur persistée du paramètre.</summary>
    public required string Value { get; set; }
}
