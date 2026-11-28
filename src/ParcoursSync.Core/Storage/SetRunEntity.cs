using ParcoursSync.Core.Domain;

namespace ParcoursSync.Core.Storage;

/// <summary>Traitement d’un set associé à une exécution, avec son bilan.</summary>
internal sealed class SetRunEntity
{
    /// <summary>Identifiant du document persisté.</summary>
    public Guid Id { get; set; }
    /// <summary>Identifiant de l’exécution parente.</summary>
    public Guid RunId { get; set; }
    /// <summary>Identifiant stable du set dans sa définition.</summary>
    public Guid SetId { get; set; }
    /// <summary>Nom visible enregistré avec la ligne.</summary>
    public required string Name { get; set; }
    /// <summary>Position du set dans l’ordre de la définition.</summary>
    public int Position { get; set; }
    /// <summary>État courant ou terminal du traitement.</summary>
    public SetRunStatus Status { get; set; }
    /// <summary>Nombre de lignes lues dans la source.</summary>
    public int RowsRead { get; set; }
    /// <summary>Nombre de lignes reconnues comme nouvelles.</summary>
    public int New { get; set; }
    /// <summary>Nombre de lignes reconnues comme modifiées.</summary>
    public int Changed { get; set; }
    /// <summary>Nombre de lignes reconnues comme inchangées.</summary>
    public int Unchanged { get; set; }
    /// <summary>Nombre de lignes disparues traitées.</summary>
    public int Removed { get; set; }
    /// <summary>Nombre d’opérations de ligne en échec.</summary>
    public int Failed { get; set; }
    /// <summary>Début UTC conservé en ticks.</summary>
    public long? StartedTicks { get; set; }
    /// <summary>Fin UTC du traitement du set, en ticks.</summary>
    public long? EndedTicks { get; set; }
    /// <summary>Résumé publiable d’un échec terminal.</summary>
    public string? Error { get; set; }
}
