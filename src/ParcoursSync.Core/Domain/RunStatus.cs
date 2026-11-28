namespace ParcoursSync.Core.Domain;

/// <summary>État global d'une exécution.</summary>
public enum RunStatus
{
    /// <summary>L’exécution est réservée ou en traitement.</summary>
    Running,
    /// <summary>L’exécution a terminé sans erreur de set.</summary>
    Succeeded,
    /// <summary>L’exécution a traité une partie des opérations et a consigné des erreurs.</summary>
    Partial,
    /// <summary>Une erreur a empêché l’exécution de réussir.</summary>
    Failed,
    /// <summary>Une demande d’annulation a interrompu l’exécution.</summary>
    Cancelled,
}
