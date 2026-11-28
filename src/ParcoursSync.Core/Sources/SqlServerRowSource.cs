using System.Data;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Data.SqlClient;
using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Security;

namespace ParcoursSync.Core.Sources;

/// <summary>Lit l'unique résultat du set en flux dans une transaction annulée.</summary>
public sealed class SqlServerRowSource : IRowSource
{
    /// <summary>Ouvre une connexion à la source puis la libère.</summary>
    public async Task TestConnectionAsync(SourceSettings source, CancellationToken cancellationToken)
    {
        await using var connection = await ConnectAsync(source, cancellationToken);
    }

    /// <summary>Ouvre une transaction destinée à être annulée avec un lecteur contrôlé par l’appelant.</summary>
    public async Task<IRowReader> OpenAsync(SourceSettings source, SyncSet definition, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var connection = await ConnectAsync(source, cancellationToken);
        SqlTransaction? transaction = null;
        SqlCommand? command = null;
        var transferred = false;
        try
        {
            transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            command = CreateCommand(connection, transaction, definition, source.CommandTimeoutSeconds);
            var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellationToken);
            var rows = new SqlServerRowReader(connection, transaction, command, reader);
            transferred = true;
            return rows;
        }
        catch (Exception error) when (error is SqlException or InvalidOperationException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new SourceQueryException();
        }
        finally
        {
            if (!transferred)
            {
                await using var connectionScope = connection;
                await using var transactionScope = transaction;
                await using var commandScope = command;
            }
        }
    }

    /// <summary>Résout les paramètres de connexion et ouvre la source sans exposer de secret en cas d’erreur.</summary>
    private static async Task<SqlConnection> ConnectAsync(SourceSettings options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        SqlConnection? connection = null;
        var established = false;
        try
        {
            connection = new SqlConnection(SecretReference.Resolve(options.ConnectionString));
            await connection.OpenAsync(cancellationToken);
            established = true;
            return connection;
        }
        catch (Exception error) when (error is SqlException or ArgumentException or InvalidOperationException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new SourceUnavailableException();
        }
        finally
        {
            if (!established && connection is not null)
            {
                await connection.DisposeAsync();
            }
        }
    }

    /// <summary>Prépare la commande de lecture avec le délai et la transaction du set.</summary>
    [SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
        Justification = "La définition est fournie par un administrateur et exécutée avec un compte source de lecture.")]
    private static SqlCommand CreateCommand(SqlConnection connection, SqlTransaction transaction, SyncSet set, int timeout) =>
        new(set.Sql, connection, transaction) { CommandTimeout = timeout };
}
