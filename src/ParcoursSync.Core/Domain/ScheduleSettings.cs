namespace ParcoursSync.Core.Domain;

/// <summary>Horaire facultatif et fuseau de référence.</summary>
public sealed record ScheduleSettings
{
    /// <summary>Expression CRON à cinq ou six champs. Une valeur nulle désactive la planification.</summary>
    public string? Cron { get; init; }

    /// <summary>Identifiant du fuseau dans lequel l’expression est évaluée.</summary>
    public string TimeZone { get; init; } = "UTC";
}
