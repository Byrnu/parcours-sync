using ParcoursSync.Core.Domain;

namespace ParcoursSync.Core.Storage;

/// <summary>Enregistrement persistant d’une exécution réservée, active ou terminée.</summary>
internal sealed class RunEntity
{
    /// <summary>Identifiant du document persisté.</summary>
    public Guid Id { get; set; }
    /// <summary>Identifiant du projet qui possède cet état.</summary>
    public Guid ProjectId { get; set; }
    /// <summary>Origine du déclenchement indiquée dans l’historique.</summary>
    public RunTrigger Trigger { get; set; }
    /// <summary>État courant ou terminal du traitement.</summary>
    public RunStatus Status { get; set; }
    /// <summary>Indique qu’il s’agit d’une resynchronisation complète.</summary>
    public bool IsFull { get; set; }
    /// <summary>Indique que les écritures Parcours ont été simulées.</summary>
    public bool IsDryRun { get; set; }
    /// <summary>Début UTC conservé en ticks.</summary>
    public long StartedTicks { get; set; }
    /// <summary>Fin UTC conservée en ticks. Une valeur nulle désigne une exécution active.</summary>
    public long? EndedTicks { get; set; }
    /// <summary>Résumé publiable d’un échec terminal.</summary>
    public string? Error { get; set; }
    /// <summary>Nom de la machine qui a lancé l’exécution.</summary>
    public string Host { get; set; } = string.Empty;
    /// <summary>Version de l’hôte consignée au démarrage de l’exécution.</summary>
    public string Version { get; set; } = string.Empty;
}
