using System.Runtime.CompilerServices;
using Microsoft.Data.SqlClient;
using ParcoursSync.Core.Domain;

namespace ParcoursSync.Core.Sources;

/// <summary>Lit les lignes typées de la source et possède la transaction de lecture.</summary>
internal sealed class SqlServerRowReader(
    SqlConnection connection,
    SqlTransaction transaction,
    SqlCommand command,
    SqlDataReader reader) : IRowReader
{
    /// <summary>Types relevés dans le schéma pour conserver la représentation des valeurs.</summary>
    private readonly string[] _types = Enumerable.Range(0, reader.FieldCount).Select(reader.GetDataTypeName).ToArray();

    /// <summary>Noms de colonnes dans l’ordre du jeu de résultats.</summary>
    public IReadOnlyList<string> Columns { get; } = Array.AsReadOnly(
        Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToArray());

    /// <summary>Énumère les lignes du seul jeu de résultats accepté.</summary>
    public async IAsyncEnumerable<RowSnapshot> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        while (await ReadNextAsync(cancellationToken) is { } row)
        {
            yield return row;
        }

        if (await HasAnotherResultAsync(cancellationToken))
        {
            throw new SourceQueryException("source_multiple_results");
        }
    }

    /// <summary>Ferme le lecteur et libère la transaction de lecture et sa connexion.</summary>
    public async ValueTask DisposeAsync()
    {
        await using var connectionScope = connection;
        await using var transactionScope = transaction;
        await using var commandScope = command;
        await reader.DisposeAsync();
        if (transaction.Connection is not null)
        {
            await transaction.RollbackAsync(CancellationToken.None);
        }
    }

    /// <summary>Avance le lecteur et traduit les erreurs en résultats de lecture publiables.</summary>
    private async Task<RowSnapshot?> ReadNextAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await reader.ReadAsync(cancellationToken) ? ConvertRow() : null;
        }
        catch (SqlException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new SourceQueryException();
        }
    }

    /// <summary>Vérifie qu’aucun jeu de résultats supplémentaire ne suit le premier.</summary>
    private async Task<bool> HasAnotherResultAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await reader.NextResultAsync(cancellationToken);
        }
        catch (SqlException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new SourceQueryException();
        }
    }

    /// <summary>Construit l’instantané de la ligne courante à partir des valeurs typées.</summary>
    private RowSnapshot ConvertRow()
    {
        var columns = new RowColumn[Columns.Count];
        try
        {
            for (var index = 0; index < columns.Length; index++)
            {
                columns[index] = new RowColumn(Columns[index], GetValue(index));
            }

            return new RowSnapshot(columns);
        }
        catch (ArgumentException)
        {
            throw new SourceQueryException("source_invalid_key");
        }
    }

    /// <summary>Lit une valeur en conservant son type et convertit la valeur nulle de la base.</summary>
    private object? GetValue(int index)
    {
        if (reader.IsDBNull(index))
        {
            return null;
        }

        return _types[index] switch
        {
            "date" => DateOnly.FromDateTime(reader.GetDateTime(index)),
            "time" => TimeOnly.FromTimeSpan(reader.GetTimeSpan(index)),
            "decimal" or "numeric" => reader.GetSqlDecimal(index),
            _ => reader.GetValue(index),
        };
    }
}
