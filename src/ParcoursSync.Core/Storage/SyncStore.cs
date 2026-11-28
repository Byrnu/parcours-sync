using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Security;

namespace ParcoursSync.Core.Storage;

/// <summary>Enregistre et consulte les exécutions, les lignes et leurs changements.</summary>
public sealed partial class SyncStore(StorageProviderFactory factory, ISecretProtector protector) : ISyncStore
{
    /// <summary>Réserve le projet en ajoutant son exécution active et signale une réservation concurrente.</summary>
    public async Task StartRunAsync(RunInfo run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        await using var database = factory.CreateContext();
        database.Runs.Add(new RunEntity
        {
            Id = run.Id,
            ProjectId = run.ProjectId,
            Trigger = run.Trigger,
            Status = RunStatus.Running,
            IsFull = run.IsFull,
            IsDryRun = run.IsDryRun,
            StartedTicks = run.StartedAt.UtcTicks,
            Host = run.Host,
            Version = run.Version,
        });
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is
            SqlException { Number: 2601 } or SqliteException { SqliteExtendedErrorCode: 2067 })
        {
            // L'index unique filtré protège les deux fournisseurs contre un second démarrage.
            throw new RunInProgressException();
        }
    }

    /// <summary>Fixe l’état terminal, le détail d’échec et l’heure de fin qui libère la réservation.</summary>
    public async Task FinishRunAsync(
        Guid id, RunStatus status, DateTimeOffset at, string? failureMessage, CancellationToken cancellationToken)
    {
        if (status == RunStatus.Running)
        {
            throw new ArgumentOutOfRangeException(nameof(status));
        }

        await using var database = factory.CreateContext();
        await database.Runs.Where(run => run.Id == id && run.EndedTicks == null).ExecuteUpdateAsync(update => update
            .SetProperty(run => run.Status, status)
            .SetProperty(run => run.EndedTicks, at.UtcTicks)
            .SetProperty(run => run.Error, failureMessage), cancellationToken);
    }

    /// <summary>Persiste l’état du set et ses compteurs dans l’historique.</summary>
    public async Task SaveSetRunAsync(SetRunInfo run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        await using var database = factory.CreateContext();
        var set = await database.SetRuns.FindAsync([run.Id], cancellationToken);
        if (set is null)
        {
            set = new SetRunEntity
            {
                Id = run.Id,
                RunId = run.RunId,
                SetId = run.SetId,
                Name = run.Name,
                Position = run.Position,
            };
            database.SetRuns.Add(set);
        }

        if (set.EndedTicks is not null)
        {
            return;
        }

        set.Status = run.Status;
        set.RowsRead = run.Counters.RowsRead;
        set.New = run.Counters.New;
        set.Changed = run.Counters.Changed;
        set.Unchanged = run.Counters.Unchanged;
        set.Removed = run.Counters.Removed;
        set.Failed = run.Counters.Failed;
        set.StartedTicks = run.StartedAt?.UtcTicks;
        set.EndedTicks = run.EndedAt?.UtcTicks;
        set.Error = run.Error;
        await database.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Inscrit un événement de journal lié à l’exécution et éventuellement à un set.</summary>
    public async Task AddLogAsync(RunLog log, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(log);
        await using var database = factory.CreateContext();
        database.LogEntries.Add(new LogEntryEntity
        {
            RunId = log.RunId,
            SetRunId = log.SetRunId,
            AtTicks = log.At.UtcTicks,
            Level = log.Level,
            Message = log.Message,
        });
        await database.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Supprime les exécutions terminées antérieures à la limite de rétention.</summary>
    public async Task<int> PurgeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        await using var database = factory.CreateContext();
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var removed = await database.Runs.Where(run => run.EndedTicks < cutoff.UtcTicks).ExecuteDeleteAsync(cancellationToken);
        await database.RowStates.Where(row => row.SyncedTicks < cutoff.UtcTicks && row.ProtectedValues != null)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.ProtectedValues, (string?)null), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return removed;
    }

    /// <summary>Clôt les exécutions restées actives après un arrêt interrompu.</summary>
    public async Task<int> RecoverInterruptedAsync(string host, DateTimeOffset at, CancellationToken cancellationToken)
    {
        await using var database = factory.CreateContext();
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var runs = database.Runs.Where(run => run.Host == host && run.EndedTicks == null && run.Trigger != RunTrigger.Cli);
        await database.SetRuns.Where(set => set.EndedTicks == null && runs.Any(run => run.Id == set.RunId))
            .ExecuteUpdateAsync(update => update.SetProperty(set => set.Status, SetRunStatus.Failed)
                .SetProperty(set => set.EndedTicks, at.UtcTicks)
                .SetProperty(set => set.Error, "Exécution interrompue."), cancellationToken);
        var recovered = await runs.ExecuteUpdateAsync(update => update.SetProperty(run => run.Status, RunStatus.Failed)
            .SetProperty(run => run.EndedTicks, at.UtcTicks)
            .SetProperty(run => run.Error, "Exécution interrompue."), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return recovered;
    }

    /// <summary>Relit le nombre de jours de rétention enregistré, s’il existe.</summary>
    public async Task<int?> GetRetentionAsync(CancellationToken cancellationToken)
    {
        await using var database = factory.CreateContext();
        var retention = await database.Settings.AsNoTracking().SingleOrDefaultAsync(setting => setting.Key == "retention.days", cancellationToken);
        return retention is null ? null : int.Parse(retention.Value, System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Enregistre le nombre de jours à utiliser pour purger les exécutions.</summary>
    public async Task SetRetentionAsync(int days, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(days, 1);
        await using var database = factory.CreateContext();
        var setting = await database.Settings.FindAsync(["retention.days"], cancellationToken);
        var value = days.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (setting is null)
        {
            database.Settings.Add(new SettingEntity { Key = "retention.days", Value = value });
        }
        else
        {
            setting.Value = value;
        }

        await database.SaveChangesAsync(cancellationToken);
    }
}
