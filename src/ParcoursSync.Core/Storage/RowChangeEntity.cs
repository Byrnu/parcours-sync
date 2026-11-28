using ParcoursSync.Core.Domain;

namespace ParcoursSync.Core.Storage;

/// <summary>Résultat d’une ligne conservé dans l’historique d’un set.</summary>
internal sealed class RowChangeEntity
{
    /// <summary>Identifiant du document persisté.</summary>
    public long Id { get; set; }
    /// <summary>Identifiant de l’exécution parente.</summary>
    public Guid RunId { get; set; }
    /// <summary>Identifiant du traitement de set associé.</summary>
    public Guid SetRunId { get; set; }
    /// <summary>Clé issue de la première colonne.</summary>
    public required string RowKey { get; set; }
    /// <summary>Classification de l’opération inscrite dans l’historique.</summary>
    public ChangeType Kind { get; set; }
    /// <summary>Liste sérialisée des colonnes dont l’état a changé.</summary>
    public required string ChangedColumns { get; set; }
    /// <summary>Statut HTTP reçu, lorsqu’un appel a répondu.</summary>
    public int? HttpStatus { get; set; }
    /// <summary>Code stable de l’échec, si disponible.</summary>
    public string? ErrorCode { get; set; }
    /// <summary>Message publiable associé à l’échec.</summary>
    public string? ErrorMessage { get; set; }
    /// <summary>Nombre d’envois de la requête.</summary>
    public int Attempts { get; set; }
    /// <summary>Valeur précédente conservée sous forme protégée lorsque configurée.</summary>
    public string? Before { get; set; }
    /// <summary>Valeur suivante conservée sous forme protégée lorsque configurée.</summary>
    public string? After { get; set; }
}
