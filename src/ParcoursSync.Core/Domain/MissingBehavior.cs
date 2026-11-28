namespace ParcoursSync.Core.Domain;

/// <summary>Action demandée pour une clé absente de la source.</summary>
public enum MissingBehavior
{
    /// <summary>Consigne la disparition sans appeler Parcours.</summary>
    Ignore,
    /// <summary>Envoie la requête de suppression configurée pour une clé disparue.</summary>
    Delete,
}
