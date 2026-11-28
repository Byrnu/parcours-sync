namespace ParcoursSync.Core.Domain;

/// <summary>Ligne lue et ordre de ses colonnes.</summary>
public sealed class RowSnapshot
{
    /// <summary>Construit un instantané à partir des colonnes ordonnées et dérive la clé de la première valeur.</summary>
    /// <param name="columns">Colonnes de la ligne, dans l’ordre fourni par la source.</param>
    /// <exception cref="ArgumentNullException">La collection de colonnes est nulle.</exception>
    /// <exception cref="ArgumentException">La première colonne ne fournit pas de clé scalaire valide.</exception>
    public RowSnapshot(IReadOnlyList<RowColumn> columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        if (columns.Count == 0 || columns[0].Value is null or DBNull)
        {
            throw new ArgumentException("La première colonne doit contenir une clé.", nameof(columns));
        }

        Columns = Array.AsReadOnly(columns.ToArray());
        Key = new RowKey(ScalarValue.CanonicalText(Columns[0].Value!));
    }

    /// <summary>Colonnes et valeurs dans l’ordre fourni par la source.</summary>
    public IReadOnlyList<RowColumn> Columns { get; }

    /// <summary>Clé de ligne extraite de la première colonne.</summary>
    public RowKey Key { get; }
}
