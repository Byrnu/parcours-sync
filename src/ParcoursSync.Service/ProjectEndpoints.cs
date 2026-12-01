using ParcoursSync.Core.Configuration;
using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Engine;
using ParcoursSync.Core.Security;
using ParcoursSync.Core.Sources;
using ParcoursSync.Core.Storage;

namespace ParcoursSync.Service;

/// <summary>Expose les projets, leur validation et le lancement manuel de leurs exécutions.</summary>
internal static class ProjectEndpoints
{
    /// <summary>Limite appliquée quand l’appelant n’en précise aucune (compatibilité de l’API).</summary>
    private const int DefaultPreviewLimit = 10;

    /// <summary>Plafond de lignes renvoyées quand l’aperçu demande « toutes les lignes ».</summary>
    private const int PreviewAllCap = 20_000;

    /// <summary>Limites acceptées : 0 désigne toutes les lignes, dans la limite de <see cref="PreviewAllCap"/>.</summary>
    private static readonly HashSet<int> PreviewLimits = [DefaultPreviewLimit, 25, 100, 250, 0];

    /// <summary>Associe les opérations sur les projets aux droits de lecture et d’administration.</summary>
    public static void Register(RouteGroupBuilder api)
    {
        var group = api.MapGroup("/projects");
        group.MapGet("", GetAllAsync);
        group.MapGet("/{id:guid}", ReadAsync);
        group.MapPost("", CreateAsync).RequireAuthorization(AccessSettings.Admin);
        group.MapPut("/{id:guid}", UpdateAsync).RequireAuthorization(AccessSettings.Admin);
        group.MapDelete("/{id:guid}", DeleteAsync).RequireAuthorization(AccessSettings.Admin);
        group.MapPost("/{id:guid}/duplicate", DuplicateAsync).RequireAuthorization(AccessSettings.Admin);
        group.MapGet("/{id:guid}/export", ExportAsync).RequireAuthorization(AccessSettings.Admin);
        group.MapPost("/import", ImportAsync).RequireAuthorization(AccessSettings.Admin);
        group.MapPost("/{id:guid}/test-connections", TestSavedAsync).RequireAuthorization(AccessSettings.Admin);
        group.MapPost("/test-connections", TestDraftAsync).RequireAuthorization(AccessSettings.Admin);
        group.MapPost("/{id:guid}/sets/{setId:guid}/preview", PreviewSavedAsync).RequireAuthorization(AccessSettings.Admin);
        group.MapPost("/preview", PreviewDraftAsync).RequireAuthorization(AccessSettings.Admin);
        group.MapPost("/{id:guid}/run", RunAsync).RequireAuthorization(AccessSettings.Admin);
    }

    /// <summary>Expose la liste des projets avec leur dernière exécution et leur prochaine échéance.</summary>
    public static async Task<IReadOnlyList<ProjectSummary>> ListAsync(
        ProjectStore projects, SyncStore store, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var definitions = await projects.ListAsync(cancellationToken);
        var runs = await store.LatestRunsAsync(cancellationToken);
        return definitions.Select(project => new ProjectSummary(
            project.Id, project.Name, project.Enabled, project.Schedule?.Cron, project.Schedule?.TimeZone,
            project.Enabled ? ScheduleCalculator.NextOccurrence(project.Schedule, now) : null,
            runs.GetValueOrDefault(project.Id))).ToArray();
    }

    /// <summary>Charge les informations nécessaires à la vue synthétique des projets.</summary>
    private static async Task<IResult> GetAllAsync(
        ProjectStore projects, SyncStore store, TimeProvider clock, CancellationToken cancellationToken) =>
        Results.Ok(await ListAsync(projects, store, clock.GetUtcNow(), cancellationToken));

    /// <summary>Expose une seule définition avec ses secrets masqués.</summary>
    private static async Task<IResult> ReadAsync(Guid id, ProjectStore projects, CancellationToken cancellationToken) =>
        await projects.GetAsync(id, cancellationToken) is { } project
            ? Results.Ok(Redact(project)) : MissingProject();

    /// <summary>Valide et crée une nouvelle définition distincte dans le magasin.</summary>
    private static async Task<IResult> CreateAsync(
        Project input, ProjectStore projects, TimeProvider clock, CancellationToken cancellationToken)
    {
        ScheduleCalculator.Next(input.Schedule, clock.GetUtcNow(), 0);
        var created = await projects.CreateAsync(input, cancellationToken);
        return Results.Created($"/api/projects/{created.Id}", Redact(created));
    }

    /// <summary>Enregistre la définition modifiée en préservant les secrets restés masqués.</summary>
    private static async Task<IResult> UpdateAsync(
        Guid id, Project input, ProjectStore projects, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (await projects.GetAsync(id, cancellationToken) is null)
        {
            return MissingProject();
        }

        ScheduleCalculator.Next(input.Schedule, clock.GetUtcNow(), 0);
        var project = await projects.SaveAsync(input with { Id = id }, matchName: false, cancellationToken);
        return Results.Ok(Redact(project));
    }

    /// <summary>Supprime le projet demandé et traduit l’absence de correspondance en réponse d’erreur.</summary>
    private static async Task<IResult> DeleteAsync(Guid id, ProjectStore projects, CancellationToken cancellationToken) =>
        await projects.DeleteAsync(id, cancellationToken) ? Results.NoContent() : MissingProject();

    /// <summary>Crée une copie modifiable d’une définition sans ses secrets directs.</summary>
    private static async Task<IResult> DuplicateAsync(
        Guid id, DuplicateRequest? input, ProjectStore projects, CancellationToken cancellationToken)
    {
        var original = await projects.GetAsync(id, cancellationToken);
        if (original is null)
        {
            return MissingProject();
        }

        var project = await projects.CreateAsync(original with
        {
            Id = Guid.Empty,
            Enabled = false,
            Name = input?.Name ?? $"{original.Name} (copie)",
            Source = original.Source with { ConnectionString = string.Empty },
            Target = original.Target with { ApiKey = string.Empty },
        }, cancellationToken);
        return Results.Created($"/api/projects/{project.Id}", Redact(project));
    }

    /// <summary>Retourne une définition transférable après retrait des secrets directs.</summary>
    private static async Task<IResult> ExportAsync(Guid id, ProjectStore projects, CancellationToken cancellationToken) =>
        await projects.GetAsync(id, cancellationToken) is { } project
            ? Results.Ok(ProjectStore.Export(project))
            : MissingProject();

    /// <summary>Charge le document fourni pour créer une définition dans le magasin.</summary>
    private static Task<IResult> ImportAsync(
        Project input, ProjectStore projects, TimeProvider clock, CancellationToken cancellationToken) =>
        CreateAsync(input with { Id = Guid.Empty, Enabled = false }, projects, clock, cancellationToken);

    /// <summary>Vérifie les deux connexions d’un projet enregistré.</summary>
    private static async Task<IResult> TestSavedAsync(
        Guid id, ProjectStore projects, ProjectInspector inspector, CancellationToken cancellationToken) =>
        await projects.GetAsync(id, cancellationToken) is { } project
            ? Results.Ok(await inspector.TestConnectionsAsync(project, cancellationToken))
            : MissingProject();

    /// <summary>Vérifie les deux connexions du brouillon fourni.</summary>
    private static async Task<IResult> TestDraftAsync(
        Project input, ProjectStore projects, ProjectInspector inspector, CancellationToken cancellationToken) =>
        Results.Ok(await inspector.TestConnectionsAsync(await ResolveDraftAsync(input, projects, cancellationToken), cancellationToken));

    /// <summary>Produit un aperçu d’un set enregistré.</summary>
    private static async Task<IResult> PreviewSavedAsync(
        Guid id, Guid setId, int? limit, ProjectStore projects, IRowSource source, CancellationToken cancellationToken)
    {
        var project = await projects.GetAsync(id, cancellationToken);
        var definition = project?.Sets.FirstOrDefault(item => item.Id == setId);
        return project is not null && definition is not null
            ? await PreviewAsync(project, definition, limit, source, cancellationToken)
            : ApiProblems.Missing("Le projet ou le set est introuvable.");
    }

    /// <summary>Produit un aperçu à partir du brouillon fourni.</summary>
    private static async Task<IResult> PreviewDraftAsync(
        PreviewRequest input, ProjectStore projects, IRowSource source, CancellationToken cancellationToken) =>
        await PreviewAsync(
            await ResolveDraftAsync(input.Project, projects, cancellationToken), input.Set, input.Limit, source, cancellationToken);

    /// <summary>
    /// Lit un échantillon borné par <paramref name="limit"/> (0 = toutes les lignes, plafonnées à
    /// <see cref="PreviewAllCap"/>), relève les défauts et rend le chemin de la première ligne.
    /// </summary>
    private static async Task<IResult> PreviewAsync(
        Project project, SyncSet definition, int? limit, IRowSource source, CancellationToken cancellationToken)
    {
        var requested = limit ?? DefaultPreviewLimit;
        if (!PreviewLimits.Contains(requested))
        {
            return ApiProblems.Problem(400, "preview.invalid_limit", "La limite de l'aperçu doit valoir 25, 100, 250 ou 0 (toutes les lignes).");
        }

        var all = requested == 0;
        var capacity = all ? PreviewAllCap : requested;
        IResult result;
        try
        {
            await using var reader = await source.OpenAsync(project.Source with
            {
                CommandTimeoutSeconds = Math.Clamp(project.Source.CommandTimeoutSeconds, 1, all ? 120 : 15),
            }, definition, cancellationToken);
            var columns = ProjectValidator.ValidateColumns(definition, reader.Columns).ToList();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var rows = new List<System.Text.Json.JsonElement>(Math.Min(capacity, 1000));
            var duplicated = false;
            var truncated = false;
            string? path = null;
            await foreach (var row in reader.ReadAsync(cancellationToken))
            {
                if (rows.Count == capacity)
                {
                    truncated = true;
                    break;
                }

                if (!seen.Add(row.Key.Value) && !duplicated)
                {
                    duplicated = true;
                    columns.Add(new("$.sql", "duplicate_key", "Une clé apparaît plus d'une fois dans l'aperçu."));
                }

                if (rows.Count == 0 && columns.Count == 0)
                {
                    try
                    {
                        path = RequestRenderer.RenderPath(definition.Request.Path, row);
                    }
                    catch (RequestRenderingException error)
                    {
                        columns.Add(new("$.request.path", error.Code, error.Message));
                    }
                }

                rows.Add(RequestRenderer.RenderBody(new RequestTemplate { IdInBody = true, NullHandling = NullHandling.Null }, row));
            }

            result = Results.Ok(new { columns = reader.Columns, rows, path, errors = columns, limit = requested, truncated });
        }
        catch (Exception failure) when (failure is SourceQueryException or SourceUnavailableException)
        {
            return ApiProblems.Problem(422, "preview.failed", "Impossible de lire l'aperçu de la source.");
        }

        return result;
    }

    /// <summary>Réserve et lance une exécution manuelle selon les options demandées.</summary>
    private static async Task<IResult> RunAsync(
        Guid id, StartRequest? input, ProjectStore projects, RunCoordinator coordinator, CancellationToken cancellationToken)
    {
        var project = await projects.GetAsync(id, cancellationToken);
        if (project is null)
        {
            return MissingProject();
        }

        var options = new RunOptions(input?.Full ?? false, input?.DryRun ?? false, input?.SetIds?.ToHashSet());
        var run = await coordinator.StartRunAsync(project, RunTrigger.Manual, options, cancellationToken);
        return Results.Accepted($"/api/runs/{run.Id}", run);
    }

    /// <summary>Récupère les valeurs d’origine correspondant aux secrets qui sont encore masqués dans le brouillon.</summary>
    private static async Task<Project> ResolveDraftAsync(Project input, ProjectStore projects, CancellationToken cancellationToken)
    {
        if (input.Id == Guid.Empty || await projects.GetAsync(input.Id, cancellationToken) is not { } saved)
        {
            return input;
        }

        return input with
        {
            Source = input.Source.ConnectionString == SecretReference.Mask ? saved.Source with
            {
                CommandTimeoutSeconds = input.Source.CommandTimeoutSeconds,
            } : input.Source,
            Target = input.Target.ApiKey == SecretReference.Mask ? input.Target with { ApiKey = saved.Target.ApiKey } : input.Target,
        };
    }

    /// <summary>Construit une définition consultable sans exposer ses secrets.</summary>
    private static object Redact(Project project) => new
    {
        project.Id,
        project.Version,
        project.Name,
        project.Enabled,
        project.Schedule,
        source = new
        {
            connectionString = Mask(project.Source.ConnectionString),
            project.Source.CommandTimeoutSeconds,
        },
        target = new
        {
            project.Target.BaseUrl,
            apiKey = Mask(project.Target.ApiKey),
            project.Target.RequestsPerMinute,
        },
        project.Sets,
    };

    /// <summary>Retourne un marqueur de présence du secret au lieu de sa valeur.</summary>
    private static string? Mask(string value) => string.IsNullOrEmpty(value) ? null : SecretReference.Mask;

    /// <summary>Façonne la réponse qui indique qu’un projet est introuvable.</summary>
    private static IResult MissingProject() => ApiProblems.Missing("Le projet est introuvable.");

    /// <summary>Informations nécessaires pour afficher un projet dans la liste.</summary>
    /// <param name="Id">Identifiant unique.</param>
    /// <param name="Name">Nom visible.</param>
    /// <param name="Enabled">Indique si le projet peut être exécuté selon un horaire.</param>
    /// <param name="Cron">Expression de planification, si définie.</param>
    /// <param name="TimeZone">Fuseau de l’horaire, si défini.</param>
    /// <param name="NextRun">Prochain déclenchement calculé, lorsqu’il existe.</param>
    /// <param name="LastRun">Dernière exécution connue, lorsqu’il en existe une.</param>
    internal sealed record ProjectSummary(
        Guid Id, string Name, bool Enabled, string? Cron, string? TimeZone, DateTimeOffset? NextRun, RunInfo? LastRun);

    /// <summary>Options envoyées pour créer la copie d’un projet.</summary>
    /// <param name="Name">Nom demandé pour la copie. Si absent, le service propose un nom.</param>
    private sealed record DuplicateRequest(string? Name);
    /// <summary>Projet brouillon et set à utiliser pour l’aperçu.</summary>
    /// <param name="Project">Définition du projet utilisée pour résoudre les paramètres source et cible.</param>
    /// <param name="Set">Définition du set à prévisualiser.</param>
    /// <param name="Limit">Nombre maximal de lignes : 25, 100, 250 ou 0 pour toutes. Absent : 10.</param>
    private sealed record PreviewRequest(Project Project, SyncSet Set, int? Limit = null);
    /// <summary>Sélection des sets et options de l’exécution manuelle.</summary>
    /// <param name="Full">Force le renvoi des lignes, y compris celles dont l’empreinte est inchangée.</param>
    /// <param name="DryRun">Simule les opérations Parcours et produit un historique de simulation.</param>
    /// <param name="SetIds">Identifiants des sets à traiter. Une valeur nulle sélectionne les sets selon la définition.</param>
    private sealed record StartRequest(bool Full, bool DryRun, Guid[]? SetIds);
}
