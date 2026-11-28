namespace ParcoursSync.Core.Domain;

/// <summary>Changement d'une ligne enregistré dans l'historique du set.</summary>
/// <param name="RowKey">Clé de la ligne associée au résultat.</param>
/// <param name="ChangeType">Classification de la modification ou de son échec.</param>
/// <param name="ChangedColumns">Noms des colonnes modifiées.</param>
/// <param name="HttpStatus">Statut HTTP reçu, si connu.</param>
/// <param name="ErrorCode">Code technique de l’échec, si connu.</param>
/// <param name="ErrorMessage">Message publiable de l’échec, si connu.</param>
/// <param name="Attempts">Nombre de tentatives d’envoi.</param>
/// <param name="Before">Valeurs précédentes conservées, si disponibles.</param>
/// <param name="After">Valeurs suivantes conservées, si disponibles.</param>
public sealed record RowChangeInfo(
    string RowKey,
    ChangeType ChangeType,
    IReadOnlyList<string> ChangedColumns,
    int? HttpStatus = null,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    int Attempts = 0,
    string? Before = null,
    string? After = null)
{
    /// <summary>Retourne le nom du type pour éviter d’afficher la clé et les valeurs de la ligne.</summary>
    public override string ToString() => nameof(RowChangeInfo);
}
