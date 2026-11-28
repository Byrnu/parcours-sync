using ParcoursSync.Core.Domain;

namespace ParcoursSync.Core.Sources;

/// <summary>Frontière de lecture de la source d'un projet.</summary>
public interface IRowSource
{
    /// <summary>Ouvre un lecteur pour un set et laisse à l’appelant la responsabilité de le libérer.</summary>
    Task<IRowReader> OpenAsync(SourceSettings source, SyncSet definition, CancellationToken cancellationToken);
    /// <summary>Vérifie l’ouverture de la source sans exécuter un set.</summary>
    Task TestConnectionAsync(SourceSettings source, CancellationToken cancellationToken);
}
