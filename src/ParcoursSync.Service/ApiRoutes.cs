using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.EntityFrameworkCore;
using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Storage;

namespace ParcoursSync.Service;

/// <summary>Regroupe les routes communes d’état, de réglages et de santé du service.</summary>
internal static class ApiRoutes
{
    /// <summary>Associe les routes d’état, de santé et de réglages aux droits applicables.</summary>
    public static void Register(WebApplication app)
    {
        var api = app.MapGroup("/api").RequireAuthorization(AccessSettings.Reader);
        api.MapGet("/antiforgery", (HttpContext context, IAntiforgery antiforgery) =>
            Results.Ok(new { token = antiforgery.GetAndStoreTokens(context).RequestToken }));
        api.MapGet("/me", (ClaimsPrincipal user, AccessSettings access) => Results.Ok(new
        {
            name = user.Identity?.Name,
            roles = !access.Entra || user.IsInRole(AccessSettings.Admin) ? new[] { AccessSettings.Admin, AccessSettings.Reader } :
                user.IsInRole(AccessSettings.Reader) ? [AccessSettings.Reader] : Array.Empty<string>(),
        }));
        api.MapGet("/status", GetStatusAsync);
        api.MapGet("/schedule", (string cron, string? timeZone, TimeProvider clock) => Results.Ok(new
        {
            next = ScheduleCalculator.Next(new ScheduleSettings { Cron = cron, TimeZone = timeZone ?? "UTC" },
                clock.GetUtcNow(), 3),
        }));
        api.MapGet("/settings", GetSettingsAsync);
        api.MapPut("/settings/retention", SetRetentionAsync).RequireAuthorization(AccessSettings.Admin);
        api.MapPost("/storage/test", CheckReadyAsync).RequireAuthorization(AccessSettings.Admin);
        api.MapGet("/help/{topic}", HelpEndpoints.ReadAsync);
        ProjectEndpoints.Register(api);
        RunEndpoints.Register(api);

        app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
        app.MapGet("/health/ready", CheckReadyAsync);
        app.MapGet("/auth/login", (AccessSettings access) => access.Entra
            ? Results.Challenge(new AuthenticationProperties { RedirectUri = "/" }, [OpenIdConnectDefaults.AuthenticationScheme])
            : Results.Redirect("/"));
        app.MapPost("/auth/logout", (AccessSettings access) => access.Entra
            ? Results.SignOut(new AuthenticationProperties { RedirectUri = "/" },
                [CookieAuthenticationDefaults.AuthenticationScheme, OpenIdConnectDefaults.AuthenticationScheme])
            : Results.NoContent()).RequireAuthorization(AccessSettings.Reader);
    }

    /// <summary>Expose l’état du service et ses informations de planification sans données sensibles.</summary>
    private static async Task<IResult> GetStatusAsync(
        ProjectStore projects, SyncStore store, StorageProviderFactory factory, AccessSettings access,
        TimeProvider clock, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var definitions = await ProjectEndpoints.ListAsync(projects, store, now, cancellationToken);
        return Results.Ok(new
        {
            version = typeof(ApiRoutes).Assembly.GetName().Version?.ToString(),
            provider = ProviderName(factory),
            entra = access.Entra,
            allowAnonymousRemote = access.AllowRemote,
            time = now,
            projects = definitions,
        });
    }

    /// <summary>Relit le fournisseur, la rétention et les paramètres publics de l’instance.</summary>
    private static async Task<IResult> GetSettingsAsync(
        SyncStore store, StorageProviderFactory factory, AccessSettings access, IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        var retention = await store.GetRetentionAsync(cancellationToken) ?? configuration.GetValue("Retention:Days", 90);
        return Results.Ok(new
        {
            retentionDays = retention,
            provider = ProviderName(factory),
            entra = access.Entra,
            version = typeof(ApiRoutes).Assembly.GetName().Version?.ToString(),
            timeZone = TimeZoneInfo.Local.Id,
        });
    }

    /// <summary>Valide et enregistre la rétention demandée.</summary>
    private static async Task<IResult> SetRetentionAsync(RetentionRequest request, SyncStore store, CancellationToken cancellationToken)
    {
        if (request.Days < 1)
        {
            return ApiProblems.Problem(422, "retention.invalid", "La rétention doit être d'au moins un jour.");
        }

        await store.SetRetentionAsync(request.Days, cancellationToken);
        return Results.NoContent();
    }

    /// <summary>Vérifie que le service peut accéder à son magasin.</summary>
    private static async Task<IResult> CheckReadyAsync(StorageProviderFactory factory, CancellationToken cancellationToken)
    {
        await using var database = factory.CreateContext();
        return await database.Database.CanConnectAsync(cancellationToken)
            ? Results.Ok(new { status = "ok" })
            : ApiProblems.Problem(503, "storage.unavailable", "Le magasin d'état est indisponible.");
    }

    /// <summary>Convertit le fournisseur interne en identifiant public stable.</summary>
    private static string ProviderName(StorageProviderFactory factory) =>
        factory.Provider == StorageProvider.Sqlite ? "sqlite" : "sqlserver";

    /// <summary>Corps de la mise à jour du nombre de jours de rétention.</summary>
    /// <param name="Days">Nombre de jours d’historique à garder.</param>
    private sealed record RetentionRequest(int Days);
}
