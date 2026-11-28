namespace ParcoursSync.Core.Domain;

/// <summary>Compteurs cumulés d'un set.</summary>
/// <param name="RowsRead">Nombre de lignes lues dans la source.</param>
/// <param name="New">Nombre de lignes nouvelles.</param>
/// <param name="Changed">Nombre de lignes modifiées.</param>
/// <param name="Unchanged">Nombre de lignes inchangées.</param>
/// <param name="Removed">Nombre de lignes disparues traitées.</param>
/// <param name="Failed">Nombre de lignes en erreur.</param>
public sealed record SyncCounters(int RowsRead = 0, int New = 0, int Changed = 0, int Unchanged = 0, int Removed = 0, int Failed = 0);
