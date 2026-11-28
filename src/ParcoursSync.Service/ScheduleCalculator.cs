using Cronos;
using ParcoursSync.Core.Configuration;
using ParcoursSync.Core.Domain;

namespace ParcoursSync.Service;

/// <summary>Calcule les prochains déclenchements dans le fuseau du projet.</summary>
public static class ScheduleCalculator
{
    /// <summary>Calcule plusieurs échéances CRON à partir d’un instant dans le fuseau du projet.</summary>
    public static IReadOnlyList<DateTimeOffset> Next(ScheduleSettings? schedule, DateTimeOffset at, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (schedule?.Cron is not { } cron)
        {
            return [];
        }

        if (!TimeZoneInfo.TryFindSystemTimeZoneById(schedule.TimeZone, out var zone))
        {
            throw new ProjectDefinitionException([new("$.schedule.timeZone", "invalid_time_zone", "Le fuseau horaire est inconnu.")]);
        }

        CronExpression expression;
        try
        {
            var format = cron.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length == 6
                ? CronFormat.IncludeSeconds : CronFormat.Standard;
            expression = CronExpression.Parse(cron, format);
        }
        catch (CronFormatException)
        {
            throw new ProjectDefinitionException([new("$.schedule.cron", "invalid_cron", "L'horaire CRON est invalide.")]);
        }

        var result = new List<DateTimeOffset>(count);
        for (var index = 0; index < count; index++)
        {
            if (expression.GetNextOccurrence(at, zone) is not { } next)
            {
                break;
            }

            result.Add(next);
            at = next;
        }

        return result;
    }

    /// <summary>Retourne la prochaine échéance de l’horaire, si définie.</summary>
    public static DateTimeOffset? NextOccurrence(ScheduleSettings? schedule, DateTimeOffset at)
    {
        var next = Next(schedule, at, 1);
        return next.Count == 0 ? null : next[0];
    }
}
