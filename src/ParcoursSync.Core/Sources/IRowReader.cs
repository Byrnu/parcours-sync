using ParcoursSync.Core.Domain;

namespace ParcoursSync.Core.Sources;

/// <summary>Schéma et flux d'un résultat, y compris lorsqu'il ne contient aucune ligne.</summary>
public interface IRowReader : IAsyncDisposable
{
    /// <summary>Schéma ordonné connu avant la lecture des valeurs.</summary>
    IReadOnlyList<string> Columns { get; }

    /// <summary>Énumère les lignes dans l’ordre de lecture et propage l’annulation.</summary>
    IAsyncEnumerable<RowSnapshot> ReadAsync(CancellationToken cancellationToken);
}
