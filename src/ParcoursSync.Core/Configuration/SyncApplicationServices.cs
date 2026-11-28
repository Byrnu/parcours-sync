using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ParcoursSync.Core.Engine;
using ParcoursSync.Core.Parcours;
using ParcoursSync.Core.Security;
using ParcoursSync.Core.Sources;
using ParcoursSync.Core.Storage;

namespace ParcoursSync.Core.Configuration;

/// <summary>Assemble les composants partagés par la CLI et le service.</summary>
public static class SyncApplicationServices
{
    /// <summary>Enregistre le moteur partagé, les fournisseurs et les services du magasin pour un hôte.</summary>
    public static IServiceCollection AddParcoursSync(this IServiceCollection services, SyncApplicationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(settings);
        var basePath = Path.GetFullPath(settings.BasePath ?? Directory.GetCurrentDirectory());
        var dataPath = Path.GetFullPath(settings.DataPath, basePath);
        var keysPath = settings.KeysPath is null ? Path.Combine(dataPath, "keys") : Path.GetFullPath(settings.KeysPath, basePath);
        var connection = settings.ConnectionString is not null
            ? SecretReference.Resolve(settings.ConnectionString)
            : new SqliteConnectionStringBuilder { DataSource = Path.Combine(dataPath, "parcours-sync.db") }.ConnectionString;
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(new StorageProviderFactory(connection, basePath));
        services.AddSingleton(new ExecutionSettings(Path.Combine(dataPath, "work")));
        LocalSecretProtector.Configure(services, keysPath);
        services.AddParcoursClient();
        services.TryAddSingleton<IRowSource, SqlServerRowSource>();
        services.AddSingleton<ProjectStore>();
        services.AddSingleton<SyncStore>();
        services.AddSingleton<ISyncStore>(provider => provider.GetRequiredService<SyncStore>());
        services.AddSingleton<ProjectInspector>();
        services.AddSingleton<SyncRunner>();
        return services;
    }
}
