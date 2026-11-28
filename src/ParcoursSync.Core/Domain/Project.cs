namespace ParcoursSync.Core.Domain;

/// <summary>Définition ordonnée d'une synchronisation.</summary>
public sealed record Project
{
    /// <summary>Identifiant stable du projet dans le magasin et l’historique.</summary>
    public Guid Id { get; init; }

    /// <summary>Version du format de définition mesurée par le validateur.</summary>
    public int Version { get; init; } = 1;

    /// <summary>Nom affiché et unique dans le magasin après normalisation.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Autorise le déclenchement par horaire.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Horaire facultatif. Sans horaire, le projet se déclenche manuellement.</summary>
    public ScheduleSettings? Schedule { get; init; }

    /// <summary>Paramètres d’accès à la base source.</summary>
    public SourceSettings Source { get; init; } = new();

    /// <summary>Paramètres d’accès à l’instance Parcours.</summary>
    public TargetSettings Target { get; init; } = new();

    /// <summary>Définitions dans leur ordre d’exécution. Les sets précédents peuvent alimenter les suivants.</summary>
    public IReadOnlyList<SyncSet> Sets { get; init; } = [];

    /// <summary>Retourne le nom du type pour protéger les paramètres de connexion.</summary>
    public override string ToString() => nameof(Project);
}
