using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Identity.Web;
using ParcoursSync.Core.Configuration;
using ParcoursSync.Core.Security;
using ParcoursSync.Core.Storage;

namespace ParcoursSync.Service;

/// <summary>Assemble le service, ses règles d'accès et l'API locale.</summary>
public static class ServiceBootstrap
{
    /// <summary>Assemble le pipeline HTTP, la sécurité et les services hébergés de Parcours Sync.</summary>
    /// <param name="args">Arguments de configuration de l’hôte.</param>
    /// <param name="configure">Configuration additionnelle du builder, notamment pour les hôtes de test.</param>
    /// <returns>Application construite, prête à démarrer.</returns>
    public static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var executableDirectory = AppContext.BaseDirectory;
        var contentRoot = Directory.Exists(Path.Combine(executableDirectory, "wwwroot")) ? executableDirectory : null;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = contentRoot });
        configure?.Invoke(builder);
        var config = builder.Configuration;
        var security = AccessSettings.Read(config);
        builder.WebHost.UseUrls(security.Urls);
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = 2 * 1024 * 1024;
        });
        builder.Host.UseWindowsService(options => options.ServiceName = config["ServiceName"] ?? "ParcoursSync");
        builder.Host.UseSystemd();
        builder.Services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
            options.SerializerOptions.RespectNullableAnnotations = true;
        });
        builder.Services.AddProblemDetails();
        builder.Services.AddParcoursSync(new SyncApplicationSettings(
            config["DataPath"] ?? "data", config["Storage:ConnectionString"],
            config["DataProtection:KeysPath"], builder.Environment.ContentRootPath));
        builder.Services.AddSingleton(security);
        ConfigureAccess(builder.Services, config, security.Entra);
        builder.Services.AddSingleton<RunEvents>();
        builder.Services.AddSingleton<RunCoordinator>();
        builder.Services.AddHostedService<StartupStorage>();
        builder.Services.AddHostedService(provider => provider.GetRequiredService<RunCoordinator>());
        builder.Services.AddHostedService<Scheduler>();

        var app = builder.Build();
        app.Use(ApplyHeadersAsync);
        app.UseExceptionHandler();
        app.Use(ApiProblems.HandleAsync);
        app.UseAuthentication();
        app.UseAuthorization();
        app.Use(CheckAccessAsync);
        app.UseDefaultFiles();
        // Sans en-tête, un navigateur réutilise d'anciens modules JS après une mise à jour (page blanche) :
        // chaque chargement revalide auprès du serveur (ETag, réponse 304 si rien n'a changé).
        app.UseStaticFiles(new StaticFileOptions
        {
            OnPrepareResponse = context => context.Context.Response.Headers.CacheControl = "no-cache",
        });
        ApiRoutes.Register(app);
        return app;
    }

    /// <summary>Configure l’authentification et les politiques d’accès adaptées à l’écoute locale ou à Entra.</summary>
    private static void ConfigureAccess(IServiceCollection services, ConfigurationManager config, bool entra)
    {
        if (entra)
        {
            if (config["Authentication:Entra:ClientSecret"] is { } secret)
            {
                config["Authentication:Entra:ClientSecret"] = SecretReference.Resolve(secret);
            }

            services.AddAuthentication(OpenIdConnectDefaults.AuthenticationScheme)
                .AddMicrosoftIdentityWebApp(config.GetSection("Authentication:Entra"));
            services.Configure<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme, options =>
            {
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
            });
        }
        else
        {
            services.AddAuthentication();
        }

        services.AddAuthorizationBuilder()
            .AddPolicy(AccessSettings.Reader, policy => policy.RequireAssertion(context =>
                !entra || (context.User.Identity?.IsAuthenticated == true &&
                    (context.User.IsInRole(AccessSettings.Reader) || context.User.IsInRole(AccessSettings.Admin)))))
            .AddPolicy(AccessSettings.Admin, policy => policy.RequireAssertion(context =>
                !entra || (context.User.Identity?.IsAuthenticated == true && context.User.IsInRole(AccessSettings.Admin))));
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, ApiProblems.AuthorizationResult>();
        services.AddAntiforgery(options =>
        {
            options.HeaderName = "X-CSRF-TOKEN";
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = entra ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
        });
    }

    /// <summary>Ajoute les en-têtes de sécurité et la politique de chargement des ressources.</summary>
    private static async Task ApplyHeadersAsync(HttpContext context, RequestDelegate next)
    {
        var headers = context.Response.Headers;
        var frameAncestors = context.Request.Path.StartsWithSegments("/api/help") ? "'self'" : "'none'";
        var access = context.RequestServices.GetRequiredService<AccessSettings>();
        var formAction = access.IdentityOrigin is { } origin ? $"'self' {origin}" : "'self'";
        headers.ContentSecurityPolicy = $"default-src 'self'; base-uri 'none'; script-src 'self'; style-src 'self'; img-src 'self'; frame-ancestors {frameAncestors}; form-action {formAction}";
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            headers.CacheControl = "no-store";
        }

        await next(context);
    }

    /// <summary>Contrôle l’accès local, les droits et le jeton antiforgery avant les opérations protégées.</summary>
    private static async Task CheckAccessAsync(HttpContext context, RequestDelegate next)
    {
        var settings = context.RequestServices.GetRequiredService<AccessSettings>();
        var address = context.Connection.RemoteIpAddress;
        if (!settings.Entra && !settings.AllowRemote && address is not null &&
            !System.Net.IPAddress.IsLoopback(address) &&
            !(address.IsIPv4MappedToIPv6 && System.Net.IPAddress.IsLoopback(address.MapToIPv4())))
        {
            await ApiProblems.Problem(403, "auth.remote_denied", "L'accès distant est désactivé.").ExecuteAsync(context);
            return;
        }

        var path = context.Request.Path;
        if (settings.Entra && (path == "/" || path == "/index.html") && context.User.Identity?.IsAuthenticated != true)
        {
            await context.ChallengeAsync();
            return;
        }

        var method = context.Request.Method;
        if ((path.StartsWithSegments("/api") || path == "/auth/logout") &&
            (HttpMethods.IsPost(method) || HttpMethods.IsPut(method) || HttpMethods.IsPatch(method) || HttpMethods.IsDelete(method)))
        {
            try
            {
                await context.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(context);
            }
            catch (AntiforgeryValidationException)
            {
                await ApiProblems.Problem(400, "auth.csrf_invalid", "Le jeton de protection de la requête est invalide.").ExecuteAsync(context);
                return;
            }
        }

        await next(context);
    }

    /// <summary>Applique les migrations et répare les exécutions interrompues lors du démarrage.</summary>
    private sealed class StartupStorage(StorageProviderFactory factory, SyncStore store, TimeProvider clock) : IHostedService
    {
        /// <summary>Met le magasin à niveau et marque les exécutions interrompues avant d’accepter du travail.</summary>
        public async Task StartAsync(CancellationToken cancellationToken)
        {
            await factory.MigrateAsync(cancellationToken);
            await store.RecoverInterruptedAsync(Environment.MachineName, clock.GetUtcNow(), cancellationToken);
        }

        /// <summary>Termine le cycle de vie du service d’initialisation du magasin.</summary>
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
