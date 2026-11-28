namespace ParcoursSync.Core.Domain;

/// <summary>Identifiant invariant de la première colonne.</summary>
public sealed record RowKey
{
    /// <summary>Construit la clé après validation de sa représentation.</summary>
    /// <param name="value">Représentation invariante de la valeur de clé.</param>
    /// <exception cref="ArgumentException">La clé est vide ou ne contient que des espaces.</exception>
    public RowKey(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("La clé de ligne est obligatoire.", nameof(value));
        }

        Value = value;
    }

    /// <summary>Représentation invariante utilisée pour comparer et retrouver la ligne.</summary>
    public string Value { get; }

    /// <summary>Retourne le nom du type afin de garder l’identifiant hors des diagnostics génériques.</summary>
    public override string ToString() => nameof(RowKey);
}
