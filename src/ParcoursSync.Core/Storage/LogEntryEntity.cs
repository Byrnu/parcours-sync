namespace ParcoursSync.Core.Storage;

/// <summary>Entrée de journal persistée pour filtrer et relire les diagnostics d’une exécution.</summary>
internal sealed class LogEntryEntity
{
    /// <summary>Identifiant du document persisté.</summary>
    public long Id { get; set; }
    /// <summary>Identifiant de l’exécution parente.</summary>
    public Guid RunId { get; set; }
    /// <summary>Identifiant du traitement de set associé.</summary>
    public Guid? SetRunId { get; set; }
    /// <summary>Instant UTC conservé en ticks.</summary>
    public long AtTicks { get; set; }
    /// <summary>Niveau utilisé pour filtrer l’entrée du journal.</summary>
    public required string Level { get; set; }
    /// <summary>Texte publiable qui peut être relu dans le journal.</summary>
    public required string Message { get; set; }
}
