using Microsoft.Extensions.DependencyInjection;
using ParcoursSync.Core.Configuration;

namespace ParcoursSync.Cli;

/// <summary>Réunit les services du moteur nécessaires à une commande.</summary>
/// <param name="Storage">Chaîne du magasin que la commande doit ouvrir, si remplacée.</param>
/// <param name="DataPath">Répertoire de travail et de données, si remplacé.</param>
internal sealed record CliContext(string? Storage, string? DataPath)
{
    /// <summary>Assemble les services CLI avec le dossier d’exécution, le magasin et le mode d’appel choisis.</summary>
    public ServiceProvider Open() => new ServiceCollection()
        .AddParcoursSync(new SyncApplicationSettings(
            DataPath ?? Environment.GetEnvironmentVariable("PARCOURS_SYNC_DATA_PATH") ?? "data",
            Storage ?? Environment.GetEnvironmentVariable("Storage__ConnectionString"),
            Environment.GetEnvironmentVariable("DataProtection__KeysPath")))
        .BuildServiceProvider();
}
