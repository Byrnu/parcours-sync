namespace ParcoursSync.Core.Domain;

/// <summary>Origine du déclenchement d'une exécution.</summary>
public enum RunTrigger
{
    /// <summary>Exécution déclenchée par le planificateur.</summary>
    Schedule,
    /// <summary>Exécution demandée via le service.</summary>
    Manual,
    /// <summary>Exécution demandée par la CLI.</summary>
    Cli,
}
