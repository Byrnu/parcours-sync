namespace ParcoursSync.Core.Domain;

/// <summary>État d'un set dans une exécution.</summary>
public enum SetRunStatus
{
    /// <summary>Le set a été inscrit dans l’exécution et attend son tour.</summary>
    Pending,
    /// <summary>Le set prépare ses lignes ou traite ses opérations.</summary>
    Running,
    /// <summary>Le set a terminé sans erreur.</summary>
    Succeeded,
    /// <summary>Le set a consigné des erreurs tout en complétant une partie de son travail.</summary>
    Partial,
    /// <summary>Une erreur a empêché le set de réussir.</summary>
    Failed,
    /// <summary>La configuration ou l’arrêt d’un set précédent a empêché son exécution.</summary>
    Skipped,
    /// <summary>L’annulation est survenue pendant le traitement du set.</summary>
    Cancelled,
}
