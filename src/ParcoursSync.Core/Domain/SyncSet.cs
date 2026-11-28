namespace ParcoursSync.Core.Domain;

/// <summary>Lecture source et opération appliquée aux lignes d'un set.</summary>
public sealed record SyncSet
{
    /// <summary>Identifiant stable utilisé pour associer les empreintes à ce set.</summary>
    public Guid Id { get; init; }

    /// <summary>Nom affiché dans les exécutions et unique dans son projet.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Inclut le set dans le traitement normal du projet.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Texte de lecture fourni par l’administrateur. La première colonne donne les clés.</summary>
    public string Sql { get; init; } = string.Empty;

    /// <summary>Envoi ligne par ligne ou par lots.</summary>
    public SyncMode Mode { get; init; }

    /// <summary>Gabarit de l’opération envoyée pour les lignes nouvelles ou modifiées.</summary>
    public RequestTemplate Request { get; init; } = new();

    /// <summary>Paramètres requis pour un envoi en lots.</summary>
    public BatchSettings? Batch { get; init; }

    /// <summary>Politique de traitement d’une ligne disparue.</summary>
    public MissingBehavior OnMissing { get; init; }

    /// <summary>Gabarit de suppression requis lorsque la politique prévoit une suppression.</summary>
    public DeleteRequestTemplate? DeleteRequest { get; init; }

    /// <summary>Interrompt le traitement du projet à la première erreur du set.</summary>
    public bool StopOnError { get; init; } = true;

    /// <summary>Conserve les valeurs avant et après sous forme protégée lorsqu’un changement est inscrit.</summary>
    public bool StoreValues { get; init; }

    /// <summary>Retourne le nom du type pour garder la définition hors des journaux génériques.</summary>
    public override string ToString() => nameof(SyncSet);
}
