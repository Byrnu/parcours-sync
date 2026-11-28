using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ParcoursSync.Core.Configuration;
using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Storage;
using ParcoursSync.Service;

namespace ParcoursSync.Tests;

/// <summary>Vérifie l’hôte HTTP, la sécurité et le cycle de vie des exécutions planifiées.</summary>
public sealed class HostedServiceTests
{
    /// <summary>Vérifie que la lecture et l’administration requièrent les rôles appropriés.</summary>
    [Fact]
    public async Task Api_EntraReaderAndAdmin_EnforcesRights()
    {
        var directory = NewDirectory();
        try
        {
            await using var app = ServiceBootstrap.Build([
                ..HostArgs(directory.FullName), "--Scheduler:Enabled=false",
                "--Authentication:Entra:Enabled=true",
                "--Authentication:Entra:TenantId=5b9bb70f-1aa0-4e0a-a943-1d893322abf8",
                "--Authentication:Entra:ClientId=bceda1d7-373e-4f16-b614-386174b1db33",
                "--Authentication:Entra:ClientSecret=valeur-fictive",
                "--Authentication:Entra:Instance=https://login.microsoftonline.com/",
            ], builder =>
            {
                builder.WebHost.UseTestServer();
                builder.Services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, HeaderIdentity>("Vérification", null);
                builder.Services.PostConfigure<AuthenticationOptions>(options =>
                {
                    options.DefaultScheme = "Vérification";
                    options.DefaultAuthenticateScheme = "Vérification";
                    options.DefaultChallengeScheme = "Vérification";
                    options.DefaultForbidScheme = "Vérification";
                });
            });
            await app.StartAsync();
            using var client = app.GetTestClient();
            client.BaseAddress = new Uri("https://localhost");
            var cookies = app.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
                .Get(CookieAuthenticationDefaults.AuthenticationScheme);
            Assert.Equal(Microsoft.AspNetCore.Http.CookieSecurePolicy.Always, cookies.Cookie.SecurePolicy);
            using var deniedPage = await client.GetAsync("/");
            Assert.Equal(HttpStatusCode.Unauthorized, deniedPage.StatusCode);
            using var anonymous = await client.GetAsync("/api/projects");
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
            client.DefaultRequestHeaders.Add("X-Test-Role", "ParcoursSync.Reader");
            var me = await client.GetFromJsonAsync<JsonElement>("/api/me");
            Assert.Equal("ParcoursSync.Reader", me.GetProperty("roles")[0].GetString());
            using var input = new StringContent(ProjectJson.Serialize(Sample()), Encoding.UTF8, "application/json");
            using var forbidden = await client.PostAsync("/api/projects", input);
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

            client.DefaultRequestHeaders.Remove("X-Test-Role");
            client.DefaultRequestHeaders.Add("X-Test-Role", "ParcoursSync.Admin");
            using var token = await client.GetAsync("/api/antiforgery");
            var body = await token.Content.ReadFromJsonAsync<JsonElement>();
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", body.GetProperty("token").GetString());
            client.DefaultRequestHeaders.Add("Cookie", Assert.Single(token.Headers.GetValues("Set-Cookie")).Split(';')[0]);
            using var authorized = new StringContent(ProjectJson.Serialize(Sample()), Encoding.UTF8, "application/json");
            using var created = await client.PostAsync("/api/projects", authorized);
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            await app.StopAsync();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Avance l’horloge du test et vérifie le succès d’une exécution planifiée dans le magasin.</summary>
    [Fact]
    public async Task Scheduler_UsesClockAndPersistsScheduledRun()
    {
        var directory = NewDirectory();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 22, 7, 0, 0, TimeSpan.Zero));
        try
        {
            await using var app = ServiceBootstrap.Build(HostArgs(directory.FullName), builder =>
            {
                builder.WebHost.UseTestServer();
                builder.Services.AddSingleton<TimeProvider>(clock);
            });
            try
            {
                await app.StartAsync();
                var projects = app.Services.GetRequiredService<ProjectStore>();
                var store = app.Services.GetRequiredService<SyncStore>();
                await projects.CreateAsync(Sample() with
                {
                    Name = "Horaire invalide dans le magasin",
                    Schedule = new ScheduleSettings { Cron = "-1 * * * *" },
                }, CancellationToken.None);
                var project = await projects.CreateAsync(Sample() with
                {
                    Schedule = new ScheduleSettings { Cron = "* * * * * *" },
                }, CancellationToken.None);
                var result = await FindScheduledRunAsync(store, project.Id, clock);
                Assert.Equal(RunTrigger.Schedule, result.Trigger);
                Assert.Equal(RunStatus.Succeeded, result.Status);
            }
            finally
            {
                // Attendre la fin du planificateur et des exécutions avant de libérer la base.
                await app.StopAsync();
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Force une erreur de maintenance et vérifie le diagnostic et l’arrêt du service.</summary>
    [Fact]
    public async Task Scheduler_FailingMaintenance_ReportsAnErrorAndStopsGracefully()
    {
        var directory = NewDirectory();
        var logger = new ObservationLogger<HostedServiceTests>();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 22, 7, 0, 0, TimeSpan.Zero));
        try
        {
            await using var app = ServiceBootstrap.Build([..HostArgs(directory.FullName), "--Retention:Days=invalide"], builder =>
            {
                builder.WebHost.UseTestServer();
                builder.Services.AddSingleton<TimeProvider>(clock);
                builder.Logging.AddProvider(logger);
            });
            try
            {
                await app.StartAsync();
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                while (!logger.Error.Task.IsCompleted)
                {
                    clock.Advance(TimeSpan.FromSeconds(1));
                    await Task.Delay(30, timeout.Token);
                }

                Assert.Contains("planificateur", await logger.Error.Task, StringComparison.Ordinal);
            }
            finally
            {
                await app.StopAsync();
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Vérifie qu’un run actif bloque le déclenchement, puis qu’un projet désactivé perd son échéance.</summary>
    [Fact]
    public async Task TickAsync_ActiveRunThenDisabledProject_SkipsAndDropsSchedule()
    {
        var directory = NewDirectory();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 22, 7, 0, 0, TimeSpan.Zero));
        var logger = new ObservationLogger<Scheduler>();
        try
        {
            await using var app = ServiceBootstrap.Build(HostArgs(directory.FullName), builder =>
                builder.Services.AddSingleton<TimeProvider>(clock));
            var provider = app.Services.GetRequiredService<StorageProviderFactory>();
            var projects = app.Services.GetRequiredService<ProjectStore>();
            var store = app.Services.GetRequiredService<SyncStore>();
            var coordinator = app.Services.GetRequiredService<RunCoordinator>();
            var configuration = app.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
            using var scheduler = new Scheduler(projects, store, coordinator, clock, configuration, logger);
            var cancellation = CancellationToken.None;
            await provider.MigrateAsync(cancellation);
            var project = await projects.CreateAsync(Sample() with
            {
                Schedule = new ScheduleSettings { Cron = "* * * * * *" },
            }, cancellation);
            var at = clock.GetUtcNow();
            var active = new RunInfo(Guid.NewGuid(), project.Id, RunTrigger.Cli, RunStatus.Running, false, false, at,
                null, null, Environment.MachineName, "1.0");
            await store.StartRunAsync(active, cancellation);

            await scheduler.TickAsync(enabled: true, cancellation);
            clock.Advance(TimeSpan.FromSeconds(1));
            await scheduler.TickAsync(enabled: true, cancellation);
            Assert.Contains("exécution est active", await logger.Warning.Task.WaitAsync(TimeSpan.FromSeconds(5)), StringComparison.Ordinal);
            await store.FinishRunAsync(active.Id, RunStatus.Succeeded, clock.GetUtcNow(), null, cancellation);
            await projects.SaveAsync(project with { Enabled = false }, matchName: false, cancellation);
            await scheduler.TickAsync(enabled: true, cancellation);

            var history = await store.ListRunsAsync(project.Id, null, null, null, 1, 5, cancellation);
            Assert.Single(history.Items);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Interroge un serveur Kestrel réel et vérifie l’absence d’en-tête identifiant le serveur.</summary>
    [Fact]
    public async Task StartAsync_RealKestrel_HidesServerHeader()
    {
        var directory = NewDirectory();
        try
        {
            await using var app = ServiceBootstrap.Build([..HostArgs(directory.FullName), "--Server:Urls=http://127.0.0.1:0"]);
            await app.StartAsync();
            using var client = new HttpClient();
            using var response = await client.GetAsync(app.Urls.Single() + "/health");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Empty(response.Headers.Server);
            await app.StopAsync();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Vérifie les chemins d’erreur distincts pour le fuseau et l’expression CRON.</summary>
    [Fact]
    public void Next_InvalidCronAndZone_ReturnFieldSpecificErrors()
    {
        var now = new DateTimeOffset(2026, 11, 22, 7, 0, 0, TimeSpan.Zero);
        var zone = Assert.Throws<ProjectDefinitionException>(() =>
            ScheduleCalculator.Next(new ScheduleSettings { Cron = "* * * * *", TimeZone = "Invalid/Zone" }, now, 1));
        var cron = Assert.Throws<ProjectDefinitionException>(() =>
            ScheduleCalculator.Next(new ScheduleSettings { Cron = "-1 * * * *" }, now, 1));
        Assert.Equal("invalid_time_zone", Assert.Single(zone.Errors).Code);
        Assert.Equal("invalid_cron", Assert.Single(cron.Errors).Code);
        Assert.Empty(ScheduleCalculator.Next(new ScheduleSettings { Cron = "0 0 31 2 *" }, now, 1));
    }

    /// <summary>Vérifie la disponibilité du magasin via le point d’entrée public du service.</summary>
    [Fact]
    public async Task Main_HealthThroughRealEntryPoint_IsReady()
    {
        var directory = NewDirectory();
        const string dataVariable = "DataPath";
        var previous = Environment.GetEnvironmentVariable(dataVariable);
        try
        {
            Environment.SetEnvironmentVariable(dataVariable, directory.FullName);
            await using var factory = new WebApplicationFactory<RunCoordinator>();
            using var client = factory.CreateClient();
            using var health = await client.GetAsync("/health/ready");
            Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        }
        finally
        {
            Environment.SetEnvironmentVariable(dataVariable, previous);
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Vérifie le refus d’une consultation distante lorsque l’écoute est locale.</summary>
    [Fact]
    public async Task Http_LocalMode_RejectsRemoteAddress()
    {
        var directory = NewDirectory();
        try
        {
            await using var app = ServiceBootstrap.Build(HostArgs(directory.FullName), builder =>
            {
                builder.WebHost.UseTestServer();
                builder.Services.AddSingleton<IStartupFilter, RemoteAddress>();
            });
            await app.StartAsync();
            using var client = app.GetTestClient();
            using var response = await client.GetAsync("/api/projects");
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            await app.StopAsync();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Avance l’horloge jusqu’à ce qu’un run planifié réussi apparaisse, avec un délai borné.</summary>
    private static async Task<RunInfo> FindScheduledRunAsync(SyncStore store, Guid projectId, FakeTimeProvider clock)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (true)
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            var page = await store.ListRunsAsync(projectId, RunStatus.Succeeded, null, null, 1, 1, timeout.Token);
            if (page.Items.Count != 0)
            {
                return page.Items[0];
            }

            await Task.Delay(30, timeout.Token);
        }
    }

    /// <summary>Prépare un magasin SQLite propre au test et désactive son pooling avant la suppression des fichiers.</summary>
    private static string[] HostArgs(string path)
    {
        var connection = new SqliteConnectionStringBuilder { DataSource = Path.Combine(path, "store.db"), Pooling = false };
        return [$"--DataPath={path}", $"--Storage:ConnectionString={connection.ConnectionString}"];
    }

    /// <summary>Crée un dossier de test unique dans le répertoire temporaire configuré.</summary>
    private static DirectoryInfo NewDirectory() => Directory.CreateDirectory(Path.Combine(
        Environment.GetEnvironmentVariable("PARCOURS_SYNC_TEST_SCRATCH") ?? Path.GetTempPath(), $"host-test-{Guid.NewGuid():N}"));

    /// <summary>Fournit une définition minimale sans identifiants réels.</summary>
    private static Project Sample() => new()
    {
        Name = "simulation",
        Source = new SourceSettings { ConnectionString = "connexion-fictive" },
        Target = new TargetSettings { BaseUrl = "http://127.0.0.1:1", ApiKey = "jeton-fictif" },
    };

    /// <summary>Fournit des rôles factices par en-tête pour tester les droits sans fournisseur externe.</summary>
    private sealed class HeaderIdentity(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        /// <summary>Construit l’identité de test à partir du rôle fourni dans l’en-tête réservé au test.</summary>
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Test-Role", out var role))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var identity = new ClaimsIdentity([
                new Claim(ClaimTypes.Name, "Vérification"), new Claim(ClaimTypes.Role, role.ToString()),
            ], Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
        }
    }

    /// <summary>Insère une adresse distante de test avant les contrôles d’accès du service.</summary>
    private sealed class RemoteAddress : IStartupFilter
    {
        /// <summary>Préfixe le pipeline par l’injection d’une adresse distante réservée à la documentation.</summary>
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, continuation) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse("192.0.2.42");
                return continuation(context);
            });
            next(app);
        };
    }
}
