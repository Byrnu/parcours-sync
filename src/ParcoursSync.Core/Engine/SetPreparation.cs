using ParcoursSync.Core.Configuration;
using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Parcours;
using ParcoursSync.Core.Sources;

namespace ParcoursSync.Core.Engine;

/// <summary>Lit et valide intégralement les lignes d’un set avant les premiers appels Parcours.</summary>
internal static class SetPreparation
{
    /// <summary>Valide le schéma et remplit le tampon avant toute opération sur la cible.</summary>
    public static async Task FillAsync(
        PreparedSet prepared, IRowSource source, SourceSettings settings, SyncSet definition, CancellationToken cancellationToken)
    {
        await using var reader = await source.OpenAsync(settings, definition, cancellationToken);
        var errors = ProjectValidator.ValidateColumns(definition, reader.Columns);
        if (errors.Count != 0)
        {
            throw new SetPreparationException(errors[0].Code);
        }

        await foreach (var row in reader.ReadAsync(cancellationToken))
        {
            await prepared.AppendAsync(Prepare(row, definition), cancellationToken);
        }
    }

    /// <summary>Transforme une ligne en empreinte et en requêtes prêtes à être envoyées.</summary>
    private static PreparedRow Prepare(RowSnapshot row, SyncSet definition)
    {
        RowFingerprint fingerprint;
        try
        {
            fingerprint = RowHasher.Compute(row);
        }
        catch (ArgumentException)
        {
            throw new SetPreparationException("source_invalid_value");
        }

        try
        {
            var request = definition.Mode == SyncMode.Batch
                ? new ParcoursRequest(definition.Request.Method, definition.Request.Path, RequestRenderer.RenderBody(definition.Request, row))
                : RequestRenderer.Render(definition.Request, row);
            var delete = definition.DeleteRequest is { } template && definition.OnMissing == MissingBehavior.Delete
                ? RequestRenderer.RenderPath(template.Path, row)
                : null;
            return new PreparedRow(row.Key.Value, fingerprint, request, delete, null);
        }
        catch (RequestRenderingException failure)
        {
            return new PreparedRow(row.Key.Value, fingerprint, null, null, failure.Code);
        }
    }
}
