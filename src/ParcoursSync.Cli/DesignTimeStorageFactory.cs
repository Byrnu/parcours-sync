using Microsoft.EntityFrameworkCore.Design;
using ParcoursSync.Core.Storage;

namespace ParcoursSync.Cli;

/// <summary>Sélectionne le modèle pour les outils de génération de migrations.</summary>
public sealed class DesignTimeStorageFactory : IDesignTimeDbContextFactory<SyncDbContext>
{
    /// <summary>Crée le contexte de migrations au moment de la conception pour le fournisseur demandé.</summary>
    public SyncDbContext CreateDbContext(string[] args)
    {
        var connection = args.Contains("sqlserver", StringComparer.OrdinalIgnoreCase)
            ? "Server=(local);Database=ParcoursSync"
            : "Data Source=data/parcours-sync.db";
        return new StorageProviderFactory(connection).CreateContext();
    }
}
