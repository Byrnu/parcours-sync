using ParcoursSync.Core.Configuration;
using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Storage;

namespace ParcoursSync.Service;

/// <summary>Évalue les horaires et effectue le nettoyage périodique du magasin.</summary>
internal sealed partial class Scheduler(
    ProjectStore projects,
    SyncStore store,
    RunCoordinator coordinator,
    TimeProvider clock,
    IConfiguration configuration,
    ILogger<Scheduler> logger) : BackgroundService
{
    /// <summary>Curseurs des horaires actifs et de leur prochaine échéance.</summary>
    private readonly Dictionary<Guid, Cursor> _schedules = [];
    /// <summary>Journée UTC où la dernière purge a été effectuée par cet hôte.</summary>
    private DateOnly? _lastPurge;

    /// <summary>Planifie des ticks à partir de l’horloge du service et répond à l’arrêt de l’hôte.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var enabled = configuration.GetValue("Scheduler:Enabled", true);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(1), clock, stoppingToken);
                await TickAsync(enabled, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception failure) when (failure is not OutOfMemoryException)
            {
                LogSchedulerFailure(logger);
            }
        }
    }

    /// <summary>Effectue la maintenance et déclenche les horaires échus lorsque la planification est active.</summary>
    internal async Task TickAsync(bool enabled, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await PurgeAsync(now, cancellationToken);
        if (enabled)
        {
            await ProcessSchedulesAsync(now, cancellationToken);
        }
    }

    /// <summary>Applique la politique de rétention une fois par journée UTC.</summary>
    private async Task PurgeAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var day = DateOnly.FromDateTime(now.UtcDateTime);
        if (_lastPurge == day)
        {
            return;
        }

        var days = await store.GetRetentionAsync(cancellationToken) ?? configuration.GetValue("Retention:Days", 90);
        await store.PurgeAsync(now.AddDays(-Math.Max(days, 1)), cancellationToken);
        _lastPurge = day;
    }

    /// <summary>Réconcilie les horaires actifs et réserve les exécutions dues.</summary>
    private async Task ProcessSchedulesAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var definitions = await projects.ListAsync(cancellationToken);
        var scheduled = definitions.Where(project => project.Enabled && project.Schedule?.Cron is not null).ToArray();
        foreach (var id in _schedules.Keys.Except(scheduled.Select(project => project.Id)).ToArray())
        {
            _schedules.Remove(id);
        }

        foreach (var project in scheduled)
        {
            try
            {
                var schedule = project.Schedule!;
                if (!_schedules.TryGetValue(project.Id, out var cursor) || cursor.Settings != schedule)
                {
                    _schedules[project.Id] = new Cursor(schedule, ScheduleCalculator.NextOccurrence(schedule, now));
                }
                else if (cursor.Next is { } next && next <= now)
                {
                    _schedules[project.Id] = cursor with { Next = ScheduleCalculator.NextOccurrence(schedule, now) };
                    await coordinator.StartRunAsync(project, RunTrigger.Schedule, new RunOptions(), cancellationToken);
                }
            }
            catch (RunInProgressException)
            {
                LogSkipped(logger, project.Id);
            }
            catch (ProjectDefinitionException)
            {
                LogInvalid(logger, project.Id);
            }
        }
    }

    /// <summary>Consigne qu’un déclenchement a été écarté parce que le projet est déjà actif.</summary>
    [LoggerMessage(1, LogLevel.Warning, "Le déclenchement du projet {ProjectId} est ignoré, une exécution est active.")]
    private static partial void LogSkipped(ILogger logger, Guid projectId);

    /// <summary>Consigne qu’un horaire de projet ne peut pas être évalué.</summary>
    [LoggerMessage(2, LogLevel.Warning, "L'horaire du projet {ProjectId} est invalide.")]
    private static partial void LogInvalid(ILogger logger, Guid projectId);

    /// <summary>Consigne un échec du tick sans propager de détail potentiellement sensible.</summary>
    [LoggerMessage(3, LogLevel.Error, "Une opération du planificateur a échoué.")]
    private static partial void LogSchedulerFailure(ILogger logger);

    /// <summary>Conserve les paramètres de l’horaire et sa prochaine échéance.</summary>
    /// <param name="Settings">Configuration à laquelle correspond la prochaine échéance.</param>
    /// <param name="Next">Instant de la prochaine échéance ou valeur nulle si l’horaire n’en produit plus.</param>
    private sealed record Cursor(ScheduleSettings Settings, DateTimeOffset? Next);
}
