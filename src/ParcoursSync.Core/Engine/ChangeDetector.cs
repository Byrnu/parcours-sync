using ParcoursSync.Core.Domain;

namespace ParcoursSync.Core.Engine;

/// <summary>Compare une ligne à son dernier état synchronisé avec succès.</summary>
public static class ChangeDetector
{
    /// <summary>Compare la ligne préparée à l’état synchronisé et détermine l’opération à effectuer.</summary>
    public static RowChange Classify(RowFingerprint? current, RowFingerprint? previous, bool full = false)
    {
        if (current is null)
        {
            ArgumentNullException.ThrowIfNull(previous);
            return new RowChange(ChangeType.Removed, []);
        }

        if (full)
        {
            return new RowChange(ChangeType.Changed, []);
        }

        if (previous is null)
        {
            return new RowChange(ChangeType.New, []);
        }

        if (current.RowHash == previous.RowHash)
        {
            return new RowChange(ChangeType.Unchanged, []);
        }

        if (current.ShapeHash != previous.ShapeHash)
        {
            return new RowChange(ChangeType.Changed, []);
        }

        var changed = current.ColumnHashes
            .Where(column => !previous.ColumnHashes.TryGetValue(column.Key, out var hash) || hash != column.Value)
            .Select(column => column.Key)
            .ToArray();
        return new RowChange(ChangeType.Changed, changed);
    }
}
