namespace ParcoursSync.Core.Domain;

/// <summary>Classement d'une ligne lors d'une exécution.</summary>
public enum ChangeType
{
    /// <summary>La clé n’a pas encore d’état synchronisé.</summary>
    New,
    /// <summary>Une valeur ou la structure de la ligne diffère de l’état conservé.</summary>
    Changed,
    /// <summary>La ligne correspond à l’état synchronisé.</summary>
    Unchanged,
    /// <summary>Une clé déjà connue a disparu du résultat source.</summary>
    Removed,
    /// <summary>L’opération associée à la ligne n’a pas abouti.</summary>
    Failed,
}
