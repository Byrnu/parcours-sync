namespace ParcoursSync.Core.Domain;

/// <summary>Colonne nommée et typée de la source.</summary>
/// <param name="Name">Nom de colonne exposé par le lecteur.</param>
/// <param name="Value">Valeur typée de la colonne ou valeur nulle.</param>
public sealed record RowColumn(string Name, object? Value)
{
    /// <summary>Retourne le nom du type pour éviter d’exposer la valeur de la colonne.</summary>
    public override string ToString() => nameof(RowColumn);
}
