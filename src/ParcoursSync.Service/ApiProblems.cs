using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using ParcoursSync.Core.Configuration;
using ParcoursSync.Core.Storage;

namespace ParcoursSync.Service;

/// <summary>Façonne les réponses d’erreur publiques de l’API interne.</summary>
internal static class ApiProblems
{
    /// <summary>Crée une réponse de problème avec un code stable et un détail publiable.</summary>
    public static IResult Problem(int status, string code, string detail, object? errors = null)
    {
        var extensions = new Dictionary<string, object?> { ["code"] = code };
        if (errors is not null)
        {
            extensions["errors"] = errors;
        }

        return Results.Problem(detail: detail, statusCode: status, extensions: extensions);
    }

    /// <summary>Construit le problème indiquant qu’une ressource ne peut être retrouvée.</summary>
    public static IResult Missing(string detail) => Problem(404, "resource.not_found", detail);

    /// <summary>Convertit une exception de traitement en réponse publique autorisée.</summary>
    public static async Task HandleAsync(HttpContext context, RequestDelegate next)
    {
        try
        {
            await next(context);
        }
        catch (Exception failure) when (!context.Response.HasStarted && failure is
            InvalidOperationException or CryptographicException or BadHttpRequestException or OperationCanceledException)
        {
            var result = failure switch
            {
                ProjectDefinitionException definition => Problem(422, "project.invalid_definition",
                    "La définition du projet est invalide.", definition.Errors),
                ProjectNameTakenException => Problem(409, "project.name_taken", "Le nom de projet est déjà utilisé."),
                RunInProgressException => Problem(409, "run.already_running", "Une exécution est déjà en cours pour ce projet."),
                BadHttpRequestException => Problem(400, "request.invalid", "La requête est invalide."),
                OperationCanceledException when context.RequestAborted.IsCancellationRequested => Results.Empty,
                _ => Problem(500, "service.failure", "Le service ne peut pas terminer l'opération."),
            };
            await result.ExecuteAsync(context);
        }
    }

    /// <summary>Traduit un refus d’autorisation en réponse cohérente pour les clients de l’API.</summary>
    internal sealed class AuthorizationResult : IAuthorizationMiddlewareResultHandler
    {
        /// <summary>Gestionnaire ASP.NET Core utilisé lorsque le refus n’a pas de réponse spécifique.</summary>
        private readonly AuthorizationMiddlewareResultHandler _fallback = new();

        /// <summary>Formate les refus d’accès de l’API et délègue les autres réponses au comportement ASP.NET Core.</summary>
        public Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
        {
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                if (authorizeResult.Challenged)
                {
                    return Problem(401, "auth.required", "Une connexion est requise.").ExecuteAsync(context);
                }

                if (authorizeResult.Forbidden)
                {
                    return Problem(403, "auth.forbidden", "Les droits sont insuffisants.").ExecuteAsync(context);
                }
            }

            return _fallback.HandleAsync(next, context, policy, authorizeResult);
        }
    }
}
