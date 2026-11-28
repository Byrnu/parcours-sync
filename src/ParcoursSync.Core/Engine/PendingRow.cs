using ParcoursSync.Core.Storage;

namespace ParcoursSync.Core.Engine;

/// <summary>Associe la ligne préparée, l’état précédent et la décision de synchronisation.</summary>
/// <param name="Prepared">Ligne préparée avant l’envoi.</param>
/// <param name="Previous">État précédemment synchronisé, si la ligne était connue.</param>
/// <param name="Classification">Résultat de la comparaison avec l’état précédent.</param>
internal sealed record PendingRow(PreparedRow Prepared, StoredRowState? Previous, RowChange Classification);
