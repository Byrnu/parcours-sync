using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Parcours;

namespace ParcoursSync.Core.Engine;

/// <summary>Suit les compteurs et décisions d’arrêt d’un set pendant son exécution.</summary>
internal sealed class SetExecution(SyncSet definition, RunInfo run, SetRunInfo setRun)
{
    /// <summary>Définition du set avec ses règles de transport et d’arrêt.</summary>
    public SyncSet Definition { get; } = definition;
    /// <summary>Exécution parente qui possède la réservation du projet.</summary>
    public RunInfo Run { get; } = run;
    /// <summary>Identité et métadonnées du traitement du set dans l’historique.</summary>
    public SetRunInfo SetRun { get; } = setRun;
    /// <summary>Compteurs cumulés du traitement en cours.</summary>
    public SyncCounters Counters { get; set; } = new();
    /// <summary>Dernier message publiable retenu en cas d’échec.</summary>
    public ApiOutcome? LastFailure { get; private set; }
    /// <summary>Indique qu’un échec empêche la poursuite du projet.</summary>
    public bool Fatal { get; private set; }
    /// <summary>Indique que l’itération doit prendre fin selon la politique du set ou la gravité de l’erreur.</summary>
    public bool Stop => Fatal || (Definition.StopOnError && LastFailure is not null);

    /// <summary>Intègre le résultat d’une opération aux compteurs et à la décision de poursuivre.</summary>
    public void Record(ChangeType classification, ApiOutcome outcome)
    {
        if (!outcome.IsSuccess)
        {
            LastFailure = outcome;
            Fatal |= outcome.IsFatal;
            Counters = Counters with { Failed = Counters.Failed + 1 };
            return;
        }

        Counters = classification switch
        {
            ChangeType.New => Counters with { New = Counters.New + 1 },
            ChangeType.Changed => Counters with { Changed = Counters.Changed + 1 },
            ChangeType.Unchanged => Counters with { Unchanged = Counters.Unchanged + 1 },
            ChangeType.Removed => Counters with { Removed = Counters.Removed + 1 },
            _ => throw new ArgumentOutOfRangeException(nameof(classification)),
        };
    }
}
