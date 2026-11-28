using System.Text.Json;
using Microsoft.Extensions.Options;
using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Engine;
using ParcoursSync.Core.Storage;

namespace ParcoursSync.Service;

/// <summary>Expose l’historique, le journal et la progression des exécutions.</summary>
internal static class RunEndpoints
{
    /// <summary>Associe les routes de lecture, de progression et d’annulation du run.</summary>
    public static void Register(RouteGroupBuilder api)
    {
        var runs = api.MapGroup("/runs");
        runs.MapGet("", ListAsync);
        runs.MapGet("/{id:guid}", DetailAsync);
        runs.MapGet("/{id:guid}/sets/{setRunId:guid}/changes", ChangesAsync);
        runs.MapGet("/{id:guid}/sets/{setRunId:guid}/changes.csv", CsvAsync);
        runs.MapGet("/{id:guid}/logs", LogsAsync);
        runs.MapGet("/{id:guid}/stream", StreamAsync);
        runs.MapPost("/{id:guid}/cancel", Cancel).RequireAuthorization(AccessSettings.Admin);
    }

    /// <summary>Valide les critères et retourne une page d’exécutions.</summary>
    private static async Task<IResult> ListAsync(
        Guid? projectId, string? status, DateTimeOffset? from, DateTimeOffset? to,
        int? page, int? pageSize, SyncStore store, CancellationToken cancellationToken)
    {
        if (!ValidPage(page, pageSize))
        {
            return InvalidPage();
        }

        if (!ReadFilter<RunStatus>(status, out var statusFilter))
        {
            return InvalidFilter();
        }

        return Results.Ok(await store.ListRunsAsync(projectId, statusFilter, from, to,
            page ?? 1, pageSize ?? 50, cancellationToken));
    }

    /// <summary>Expose l’exécution et les traitements de sets qui la composent.</summary>
    private static async Task<IResult> DetailAsync(Guid id, SyncStore store, CancellationToken cancellationToken)
    {
        var run = await store.GetRunAsync(id, cancellationToken);
        return run is null ? ApiProblems.Missing("L'exécution est introuvable.")
            : Results.Ok(new { run, sets = await store.ListSetsAsync(id, cancellationToken) });
    }

    /// <summary>Filtre et pagine les changements d’un set.</summary>
    private static async Task<IResult> ChangesAsync(
        Guid id, Guid setRunId, string? type, string? q, int? page, int? pageSize,
        SyncStore store, CancellationToken cancellationToken)
    {
        if (!ValidPage(page, pageSize))
        {
            return InvalidPage();
        }

        if (!ReadFilter<ChangeType>(type, out var typeFilter))
        {
            return InvalidFilter();
        }

        return Results.Ok(await store.ListChangesAsync(id, setRunId, typeFilter, q, page ?? 1, pageSize ?? 50, cancellationToken));
    }

    /// <summary>Filtre et pagine les événements du journal d’une exécution.</summary>
    private static async Task<IResult> LogsAsync(
        Guid id, Guid? setRunId, string? level, int? page, int? pageSize, SyncStore store, CancellationToken cancellationToken)
    {
        if (!ValidPage(page, pageSize))
        {
            return InvalidPage();
        }

        return Results.Ok(await store.ListLogsAsync(id, setRunId, level, page ?? 1, pageSize ?? 50, cancellationToken));
    }

    /// <summary>Demande l’interruption d’un run en cours et signale un conflit si celui-ci est déjà terminé.</summary>
    private static IResult Cancel(Guid id, RunCoordinator coordinator) => coordinator.Cancel(id)
        ? Results.Accepted($"/api/runs/{id}")
        : ApiProblems.Problem(409, "run.not_running", "L'exécution n'est plus active.");

    /// <summary>Diffuse la progression d’une exécution aux abonnés SSE jusqu’à son terme.</summary>
    private static async Task StreamAsync(
        Guid id, HttpContext context, SyncStore store, RunEvents events,
        IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions> json, CancellationToken cancellationToken)
    {
        using var subscription = events.Subscribe(id);
        var run = await store.GetRunAsync(id, cancellationToken);
        if (run is null)
        {
            await ApiProblems.Missing("L'exécution est introuvable.").ExecuteAsync(context);
            return;
        }

        context.Response.ContentType = "text/event-stream";
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers["X-Accel-Buffering"] = "no";
        if (run.Status != RunStatus.Running)
        {
            await WriteEventAsync(context.Response, new RunEvent("run-completed", run), json.Value.SerializerOptions, cancellationToken);
            return;
        }

        await context.Response.WriteAsync(": connecté\n\n", cancellationToken);
        await context.Response.Body.FlushAsync(cancellationToken);
        await foreach (var update in subscription.Reader.ReadAllAsync(cancellationToken))
        {
            await WriteEventAsync(context.Response, update, json.Value.SerializerOptions, cancellationToken);
        }
    }

    /// <summary>Encode un événement SSE et vide le tampon pour le rendre visible au client.</summary>
    private static async Task WriteEventAsync(
        HttpResponse response, RunEvent update, JsonSerializerOptions options, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Serialize(update, options);
        await response.WriteAsync($"event: {update.Kind}\ndata: {payload}\n\n", cancellationToken);
        await response.Body.FlushAsync(cancellationToken);
    }

    /// <summary>Exporte les changements filtrés sans inclure les valeurs de ligne.</summary>
    private static async Task CsvAsync(
        Guid id, Guid setRunId, string? type, string? q, HttpContext context, SyncStore store, CancellationToken cancellationToken)
    {
        if (!ReadFilter<ChangeType>(type, out var typeFilter))
        {
            await InvalidFilter().ExecuteAsync(context);
            return;
        }

        var response = context.Response;
        response.ContentType = "text/csv; charset=utf-8";
        response.Headers.ContentDisposition = "attachment; filename=changements.csv";
        await response.WriteAsync("clé,type,colonnes,statut,code\r\n", cancellationToken);
        const int size = 200;
        for (var page = 1; ; page++)
        {
            var changes = await store.ListChangesAsync(id, setRunId, typeFilter, q, page, size, cancellationToken);
            foreach (var change in changes.Items)
            {
                var row = string.Join(',', CsvField(change.RowKey), CsvField(change.ChangeType.ToString()),
                    CsvField(string.Join(", ", change.ChangedColumns)),
                    change.HttpStatus?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
                    CsvField(change.ErrorCode ?? string.Empty));
                await response.WriteAsync(row + "\r\n", cancellationToken);
            }

            if (changes.Items.Count < size)
            {
                return;
            }
        }
    }

    /// <summary>Échappe une valeur selon les règles CSV et neutralise les préfixes de formule.</summary>
    private static string CsvField(string field)
    {
        var prefix = field.Length != 0 && field.AsSpan().TrimStart() is var trimmed && trimmed.Length != 0 &&
            trimmed[0] is '=' or '+' or '-' or '@' ? "'" : string.Empty;
        return "\"" + prefix + field.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }

    /// <summary>Vérifie les bornes du numéro de page et de sa taille.</summary>
    private static bool ValidPage(int? page, int? size) => page is null or >= 1 && size is null or (>= 1 and <= 200);

    /// <summary>Construit la réponse de validation d’une pagination invalide.</summary>
    private static IResult InvalidPage() => ApiProblems.Problem(422, "page.invalid", "La pagination est invalide.");

    /// <summary>Construit la réponse de validation d’un type de filtre inconnu.</summary>
    private static IResult InvalidFilter() => ApiProblems.Problem(422, "filter.invalid", "Le filtre est invalide.");

    /// <summary>Interprète un filtre d’énumération ou laisse la recherche sans filtre.</summary>
    private static bool ReadFilter<T>(string? input, out T? result) where T : struct, Enum
    {
        result = null;
        if (string.IsNullOrWhiteSpace(input))
        {
            return true;
        }

        if (!Enum.TryParse<T>(input, ignoreCase: true, out var value) || !Enum.IsDefined(value) ||
            !string.Equals(input, value.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        result = value;
        return true;
    }
}
