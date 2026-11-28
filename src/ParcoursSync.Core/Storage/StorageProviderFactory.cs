using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ParcoursSync.Core.Storage;

/// <summary>Crée le même contexte pour les deux fournisseurs du magasin.</summary>
public sealed class StorageProviderFactory
{
    /// <summary>Options immuables réutilisées lors de la création d’un contexte.</summary>
    private readonly DbContextOptions<SyncDbContext> _options;
    /// <summary>Chemin absolu du fichier persistant qu’il faut pouvoir créer lors de la migration.</summary>
    private readonly string? _sqliteFile;

    /// <summary>Choisit le fournisseur et configure le contexte commun et ses migrations.</summary>
    public StorageProviderFactory(string connectionString, string? basePath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        Provider = Detect(connectionString);
        var builder = new DbContextOptionsBuilder<SyncDbContext>();
        if (Provider == StorageProvider.Sqlite)
        {
            var sqlite = new SqliteConnectionStringBuilder(connectionString);
            if (sqlite.Mode != SqliteOpenMode.Memory && sqlite.DataSource != ":memory:")
            {
                _sqliteFile = Path.GetFullPath(sqlite.DataSource, basePath ?? Environment.CurrentDirectory);
                sqlite.DataSource = _sqliteFile;
            }

            sqlite.ForeignKeys = true;
            builder.UseSqlite(sqlite.ConnectionString, options => options.MigrationsAssembly("ParcoursSync.Migrations.Sqlite"));
        }
        else
        {
            builder.UseSqlServer(connectionString, options => options.MigrationsAssembly("ParcoursSync.Migrations.SqlServer"));
        }

        _options = builder.Options;
    }

    /// <summary>Fournisseur sélectionné à partir de la chaîne de connexion.</summary>
    public StorageProvider Provider { get; }

    /// <summary>Identifie le fournisseur selon le format de connexion attendu.</summary>
    /// <param name="connectionString">Chaîne de connexion au magasin.</param>
    /// <returns>Fournisseur dont le format correspond à cette chaîne.</returns>
    /// <exception cref="ArgumentException">La chaîne ne désigne aucun fournisseur reconnu.</exception>
    public static StorageProvider Detect(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        try
        {
            var sqlite = new SqliteConnectionStringBuilder(connectionString);
            if (!string.IsNullOrWhiteSpace(sqlite.DataSource))
            {
                return StorageProvider.Sqlite;
            }
        }
        catch (ArgumentException)
        {
            // Une chaîne SQL Server utilise des paramètres absents du format SQLite.
        }

        try
        {
            var server = new SqlConnectionStringBuilder(connectionString);
            if (!string.IsNullOrWhiteSpace(server.DataSource))
            {
                return StorageProvider.SqlServer;
            }
        }
        catch (ArgumentException)
        {
            // L'erreur publique ne doit pas inclure la chaîne ni ses paramètres.
        }

        throw new ArgumentException("La chaîne du magasin est invalide.", nameof(connectionString));
    }

    /// <summary>Crée un contexte indépendant que l’appelant doit libérer.</summary>
    public SyncDbContext CreateContext() => new(_options);

    /// <summary>Crée le dossier de SQLite au besoin et applique les migrations du fournisseur.</summary>
    public async Task MigrateAsync(CancellationToken cancellationToken)
    {
        if (_sqliteFile is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_sqliteFile)!);
        }

        await using var database = CreateContext();
        await database.Database.MigrateAsync(cancellationToken);
    }
}
