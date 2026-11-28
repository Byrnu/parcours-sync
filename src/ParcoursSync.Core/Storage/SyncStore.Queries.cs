using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ParcoursSync.Core.Domain;

namespace ParcoursSync.Core.Storage;

// Requêtes de lecture et projections de l’historique.
public sealed partial class SyncStore
{
    /// <summary>Retourne la dernière exécution connue pour chaque projet.</summary>
    public async Task<IReadOnlyDictionary<Guid, RunInfo>> LatestRunsAsync(CancellationToken cancellationToken)
    {
        await using var database = factory.CreateContext();
        var rows = await database.Runs.AsNoTracking().GroupBy(run => run.ProjectId)
            .Select(group => group.OrderByDescending(run => run.StartedTicks).ThenBy(run => run.Id).First())
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(row => row.ProjectId, Map);
    }

    /// <summary>Recherche une exécution par son identifiant.</summary>
    public async Task<RunInfo?> GetRunAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var database = factory.CreateContext();
        var entity = await database.Runs.AsNoTracking().SingleOrDefaultAsync(run => run.Id == id, cancellationToken);
        return entity is null ? null : Map(entity);
    }

    /// <summary>Filtre et pagine les exécutions de la plus récente à la plus ancienne.</summary>
    public async Task<PageResult<RunInfo>> ListRunsAsync(
        Guid? projectId, RunStatus? status, DateTimeOffset? from, DateTimeOffset? to,
        int page, int pageSize, CancellationToken cancellationToken)
    {
        await using var database = factory.CreateContext();
        var query = database.Runs.AsNoTracking().AsQueryable();
        if (projectId is not null)
        {
            query = query.Where(run => run.ProjectId == projectId);
        }

        if (status is not null)
        {
            query = query.Where(run => run.Status == status);
        }

        if (from is not null)
        {
            query = query.Where(run => run.StartedTicks >= from.Value.UtcTicks);
        }

        if (to is not null)
        {
            query = query.Where(run => run.StartedTicks <= to.Value.UtcTicks);
        }

        var total = await query.CountAsync(cancellationToken);
        var rows = await query.OrderByDescending(run => run.StartedTicks).ThenBy(run => run.Id)
            .Skip(Offset(page, pageSize)).Take(pageSize).ToListAsync(cancellationToken);
        return new PageResult<RunInfo>(rows.Select(Map).ToArray(), total);
    }

    /// <summary>Relit les sets d’une exécution selon leur position.</summary>
    public async Task<IReadOnlyList<SetRunInfo>> ListSetsAsync(Guid runId, CancellationToken cancellationToken)
    {
        await using var database = factory.CreateContext();
        var sets = await database.SetRuns.AsNoTracking().Where(set => set.RunId == runId).OrderBy(set => set.Position)
            .ToListAsync(cancellationToken);
        return sets.Select(set => new SetRunInfo(set.Id, set.RunId, set.SetId, set.Name, set.Position, set.Status,
            new SyncCounters(set.RowsRead, set.New, set.Changed, set.Unchanged, set.Removed, set.Failed),
            At(set.StartedTicks), At(set.EndedTicks), set.Error)).ToArray();
    }

    /// <summary>Filtre l’historique d’un set et relit les valeurs protégées lorsqu’elles ont été conservées.</summary>
    public async Task<PageResult<RowChangeInfo>> ListChangesAsync(
        Guid runId, Guid setRunId, ChangeType? type, string? key, int page, int pageSize, CancellationToken cancellationToken)
    {
        await using var database = factory.CreateContext();
        var query = database.RowChanges.AsNoTracking().Where(change => change.RunId == runId && change.SetRunId == setRunId);
        if (type is not null)
        {
            query = query.Where(change => change.Kind == type);
        }

        if (!string.IsNullOrWhiteSpace(key))
        {
            query = query.Where(change => change.RowKey.Contains(key));
        }

        var total = await query.CountAsync(cancellationToken);
        var changes = await query.OrderBy(change => change.Id).Skip(Offset(page, pageSize)).Take(pageSize)
            .ToListAsync(cancellationToken);
        return new PageResult<RowChangeInfo>(changes.Select(change => new RowChangeInfo(
            change.RowKey,
            change.Kind,
            JsonSerializer.Deserialize<string[]>(change.ChangedColumns) ?? [],
            change.HttpStatus,
            change.ErrorCode,
            change.ErrorMessage,
            change.Attempts,
            UnprotectOptional(change.Before),
            UnprotectOptional(change.After))).ToArray(), total);
    }

    /// <summary>Filtre et pagine les entrées du journal dans l’ordre d’écriture.</summary>
    public async Task<PageResult<RunLog>> ListLogsAsync(
        Guid runId, Guid? setRunId, string? level, int page, int pageSize, CancellationToken cancellationToken)
    {
        await using var database = factory.CreateContext();
        var query = database.LogEntries.AsNoTracking().Where(log => log.RunId == runId);
        if (setRunId is not null)
        {
            query = query.Where(log => log.SetRunId == setRunId);
        }

        if (!string.IsNullOrWhiteSpace(level))
        {
            query = query.Where(log => log.Level == level);
        }

        var total = await query.CountAsync(cancellationToken);
        var logs = await query.OrderBy(log => log.Id).Skip(Offset(page, pageSize)).Take(pageSize).ToListAsync(cancellationToken);
        return new PageResult<RunLog>(logs.Select(log => new RunLog(
            log.RunId, log.SetRunId, At(log.AtTicks), log.Level, log.Message)).ToArray(), total);
    }

    /// <summary>Convertit le numéro de page en offset en bornant le résultat au maximum accepté.</summary>
    private static int Offset(int page, int pageSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        return (int)Math.Min((page - 1L) * pageSize, int.MaxValue);
    }

    /// <summary>Projette l’entité persistée vers le contrat utilisé par le moteur et les hôtes.</summary>
    private static RunInfo Map(RunEntity run) => new(
        run.Id, run.ProjectId, run.Trigger, run.Status, run.IsFull, run.IsDryRun,
        At(run.StartedTicks), At(run.EndedTicks), run.Error, run.Host, run.Version);

    /// <summary>Convertit les ticks persistés en instant UTC lorsqu’ils sont présents.</summary>
    private static DateTimeOffset At(long ticks) => new(ticks, TimeSpan.Zero);

    /// <summary>Convertit les ticks persistés en instant UTC lorsqu’ils sont présents.</summary>
    private static DateTimeOffset? At(long? ticks) => ticks is null ? null : At(ticks.Value);
}
