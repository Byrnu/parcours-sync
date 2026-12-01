using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ParcoursSync.Core.Configuration;
using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Parcours;
using ParcoursSync.Core.Sources;
using ParcoursSync.Service;

namespace ParcoursSync.Tests;

/// <summary>Vérifie le contrat HTTP du service et les parcours utilisateur qu’il expose.</summary>
public sealed class ServiceTests
{
    /// <summary>Options JSON utilisées pour vérifier les contrats HTTP dans les tests.</summary>
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };
    /// <summary>Exerce la création, l’exécution et la consultation d’un projet avec masquage des secrets.</summary>
    [Fact]
    public async Task Api_RegistersAndRunsProject_ExposesRedactedHistory()
    {
        var cancellation = CancellationToken.None;
        var scratch = Environment.GetEnvironmentVariable("PARCOURS_SYNC_TEST_SCRATCH") ?? Path.GetTempPath();
        var directory = Directory.CreateDirectory(Path.Combine(scratch, $"service-test-{Guid.NewGuid():N}"));
        var connection = new SqliteConnectionStringBuilder
        {
            Pooling = false,
            DataSource = Path.Combine(directory.FullName, "magasin.db"),
        };
        try
        {
            await using var app = ServiceBootstrap.Build([
                $"--DataPath={directory.FullName}", $"--Storage:ConnectionString={connection.ConnectionString}",
                "--Scheduler:Enabled=false",
            ], builder =>
            {
                builder.WebHost.UseTestServer();
                builder.Services.RemoveAll<IRowSource>();
                builder.Services.RemoveAll<IParcoursClient>();
                builder.Services.AddSingleton<IRowSource, TestSource>();
                builder.Services.AddSingleton<IParcoursClient, TestTarget>();
            });
            app.MapGet("/verification/erreur", (Func<IResult>)(() => throw new InvalidOperationException("valeur-fictive")));
            app.MapGet("/verification/requete", (Func<IResult>)(() => throw new BadHttpRequestException("valeur-fictive")));
            app.MapGet("/verification/annulation", (HttpContext context) =>
            {
                context.RequestAborted = new CancellationToken(canceled: true);
                throw new OperationCanceledException(context.RequestAborted);
            });
            await app.StartAsync(cancellation);
            using var client = app.GetTestClient();
            await CheckProjectRunAsync(client);
            await CheckServiceErrorsAsync(client);
            await app.StopAsync(cancellation);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Vérifie que le service refuse une écoute distante non authentifiée sans autorisation explicite.</summary>
    [Fact]
    public void Build_RemoteWithoutAuthentication_RejectsTheBinding()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            ServiceBootstrap.Build(["--Server:Urls=http://0.0.0.0:5280"]));

        Assert.Contains("machine locale", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Vérifie l’évaluation d’un horaire à six champs dans le fuseau demandé.</summary>
    [Fact]
    public void Next_UsesProjectTimeZoneAndAcceptsSixCronFields()
    {
        var at = new DateTimeOffset(2026, 11, 22, 4, 0, 0, TimeSpan.Zero);
        var times = ScheduleCalculator.Next(new ScheduleSettings
        {
            Cron = "0 0 2 * * *",
            TimeZone = "America/Toronto",
        }, at, 3);

        Assert.Equal(3, times.Count);
        Assert.Equal(new DateTimeOffset(2026, 11, 22, 7, 0, 0, TimeSpan.Zero), times[0]);
    }

    /// <summary>Vérifie le traitement initial du projet via l’API du service.</summary>
    private static async Task CheckProjectRunAsync(HttpClient client)
    {
        using var ready = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        Assert.Equal("nosniff", Assert.Single(ready.Headers.GetValues("X-Content-Type-Options")));
        await CheckOptionsAsync(client);
        var project = new Project
        {
            Name = "simulation",
            Source = new SourceSettings { ConnectionString = "connexion-fictive" },
            Target = new TargetSettings { BaseUrl = "https://example.test", ApiKey = "jeton-fictif" },
            Sets =
            [
                new SyncSet
                {
                    Name = "sites",
                    Sql = "définition",
                    Request = new RequestTemplate { Path = "/api/v1/sites/{id}" },
                },
            ],
        };
        using var definitionWithoutToken = new StringContent(ProjectJson.Serialize(project), Encoding.UTF8, "application/json");
        using var insecure = await client.PostAsync("/api/projects", definitionWithoutToken);
        Assert.Equal(HttpStatusCode.BadRequest, insecure.StatusCode);
        await SetCsrfAsync(client);

        using var definitionWithToken = new StringContent(ProjectJson.Serialize(project), Encoding.UTF8, "application/json");
        using var created = await client.PostAsync("/api/projects", definitionWithToken);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var location = created.Headers.Location!.ToString();
        var body = await created.Content.ReadAsStringAsync();
        Assert.DoesNotContain("connexion-fictive", body, StringComparison.Ordinal);
        Assert.DoesNotContain("jeton-fictif", body, StringComparison.Ordinal);
        using var definition = JsonDocument.Parse(body);
        Assert.Equal("••••", definition.RootElement.GetProperty("target").GetProperty("apiKey").GetString());
        await CheckProjectCrudAsync(client, location, project);
        var setId = definition.RootElement.GetProperty("sets")[0].GetProperty("id").GetGuid();
        using var preview = await client.PostAsync($"{location}/sets/{setId}/preview", null);
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);

        using var started = await client.PostAsJsonAsync($"{location}/run", new { dryRun = false });
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        var runLink = started.Headers.Location!.ToString();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var events = await client.GetStringAsync(runLink + "/stream", timeout.Token);
        Assert.Contains("event: run-completed", events, StringComparison.Ordinal);
        var detail = await client.GetFromJsonAsync<JsonElement>(runLink);
        Assert.Equal("succeeded", detail.GetProperty("run").GetProperty("status").GetString());
        Assert.StartsWith("event: run-completed", await client.GetStringAsync(runLink + "/stream", timeout.Token), StringComparison.Ordinal);
        var set = detail.GetProperty("sets")[0];
        Assert.Equal(1, set.GetProperty("counters").GetProperty("new").GetInt32());

        var errors = await client.GetFromJsonAsync<JsonElement>($"{runLink}/sets/{set.GetProperty("id").GetGuid()}/changes");
        Assert.Equal(1, errors.GetProperty("total").GetInt32());
        var history = await client.GetFromJsonAsync<JsonElement>(runLink + "/logs");
        Assert.Equal(1, history.GetProperty("total").GetInt32());
        await CheckRunQueriesAsync(client, runLink, set.GetProperty("id").GetGuid());
        var projects = await client.GetFromJsonAsync<JsonElement>("/api/projects");
        Assert.Equal("succeeded", projects[0].GetProperty("lastRun").GetProperty("status").GetString());

        using var exported = await client.GetAsync(location + "/export");
        var export = await exported.Content.ReadAsStringAsync();
        Assert.DoesNotContain("jeton-fictif", export, StringComparison.Ordinal);
        using var deleted = await client.DeleteAsync(location);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        using var missing = await client.GetAsync(runLink);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        await CheckNotFoundAsync(client, location, setId);
        await CheckCancellationAsync(client, project);
        await CheckBulkExportAsync(client, project);
    }

    /// <summary>Vérifie les opérations de contrôle et les paramètres renvoyés par le service.</summary>
    private static async Task CheckOptionsAsync(HttpClient client)
    {
        Assert.Equal("ok", (await client.GetFromJsonAsync<JsonElement>("/health")).GetProperty("status").GetString());
        var status = await client.GetFromJsonAsync<JsonElement>("/api/status");
        Assert.False(status.GetProperty("entra").GetBoolean());
        var user = await client.GetFromJsonAsync<JsonElement>("/api/me");
        Assert.Equal(2, user.GetProperty("roles").GetArrayLength());
        var schedule = await client.GetFromJsonAsync<JsonElement>("/api/schedule?cron=0%202%20*%20*%20*&timeZone=UTC");
        Assert.Equal(3, schedule.GetProperty("next").GetArrayLength());
        Assert.Equal(90, (await client.GetFromJsonAsync<JsonElement>("/api/settings")).GetProperty("retentionDays").GetInt32());
        Assert.Contains("Microsoft Entra ID", await client.GetStringAsync("/api/help/entra"), StringComparison.Ordinal);
        Assert.Contains("React 18.3.1", await client.GetStringAsync("/api/help/licences"), StringComparison.Ordinal);
        Assert.Contains("Signaler une vulnérabilité", await client.GetStringAsync("/api/help/politique"), StringComparison.Ordinal);
        Assert.Contains("Format d'un projet", await client.GetStringAsync("/api/help/sets"), StringComparison.Ordinal);
        Assert.Contains("Renseignements", await client.GetStringAsync("/api/help/securite"), StringComparison.OrdinalIgnoreCase);
        using var helpMissing = await client.GetAsync("/api/help/introuvable");
        Assert.Equal(HttpStatusCode.NotFound, helpMissing.StatusCode);
    }

    /// <summary>Vérifie les opérations de cycle de vie du projet et la conservation des secrets masqués.</summary>
    private static async Task CheckProjectCrudAsync(HttpClient client, string path, Project definition)
    {
        using var found = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, found.StatusCode);
        using var checks = await client.PostAsync(path + "/test-connections", null);
        Assert.Equal(HttpStatusCode.OK, checks.StatusCode);
        using var storage = await client.PostAsync("/api/storage/test", null);
        Assert.Equal(HttpStatusCode.OK, storage.StatusCode);
        using var invalidRetention = await client.PutAsJsonAsync("/api/settings/retention", new { days = 0 });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalidRetention.StatusCode);
        using var retention = await client.PutAsJsonAsync("/api/settings/retention", new { days = 60 });
        Assert.Equal(HttpStatusCode.NoContent, retention.StatusCode);
        Assert.Equal(60, (await client.GetFromJsonAsync<JsonElement>("/api/settings")).GetProperty("retentionDays").GetInt32());

        using var duplicate = await client.PostAsJsonAsync(path + "/duplicate", new { name = "copie de simulation" });
        Assert.Equal(HttpStatusCode.Created, duplicate.StatusCode);
        var copy = await duplicate.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(copy.GetProperty("enabled").GetBoolean());
        Assert.Equal(JsonValueKind.Null, copy.GetProperty("source").GetProperty("connectionString").ValueKind);
        using var deleteCopy = await client.DeleteAsync(duplicate.Headers.Location!.ToString());
        Assert.Equal(HttpStatusCode.NoContent, deleteCopy.StatusCode);

        using var invalidProject = new StringContent(ProjectJson.Serialize(definition with { Name = "" }), Encoding.UTF8, "application/json");
        using var refused = await client.PostAsync("/api/projects", invalidProject);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        using var duplicateName = new StringContent(ProjectJson.Serialize(definition), Encoding.UTF8, "application/json");
        using var conflict = await client.PostAsync("/api/projects", duplicateName);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);

        var stored = await found.Content.ReadFromJsonAsync<JsonElement>();
        using var updated = await client.PutAsync(path, new StringContent(stored.GetRawText(), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var draft = ProjectJson.Deserialize(stored.GetRawText());
        using var draftCheck = await client.PostAsJsonAsync("/api/projects/test-connections", draft, Wire);
        Assert.True((await draftCheck.Content.ReadFromJsonAsync<JsonElement>())[0].GetProperty("succeeded").GetBoolean());
        using var draftPreview = await client.PostAsJsonAsync("/api/projects/preview", new
        {
            project = draft,
            set = definition.Sets[0] with { Sql = "aperçu avec doublon", Request = new RequestTemplate { Path = "/api/v1/sites/{name}" } },
        }, Wire);
        var sample = await draftPreview.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, sample.GetProperty("errors").GetArrayLength());
        using var failedPreview = await client.PostAsJsonAsync("/api/projects/preview", new
        {
            project = definition,
            set = definition.Sets[0] with { Sql = "aperçu refusé" },
        }, Wire);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, failedPreview.StatusCode);
        using var importedJson = new StringContent(ProjectJson.Serialize(definition with { Name = "importation" }), Encoding.UTF8, "application/json");
        using var imported = await client.PostAsync("/api/projects/import", importedJson);
        Assert.Equal(HttpStatusCode.Created, imported.StatusCode);
        using var deleteImport = await client.DeleteAsync(imported.Headers.Location!.ToString());
        Assert.Equal(HttpStatusCode.NoContent, deleteImport.StatusCode);
    }

    /// <summary>Vérifie la lecture des exécutions, de leurs changements et de leurs journaux.</summary>
    private static async Task CheckRunQueriesAsync(HttpClient client, string path, Guid setId)
    {
        var csv = await client.GetStringAsync($"{path}/sets/{setId}/changes.csv?type=new&q=A");
        Assert.Contains("clé,type,colonnes", csv, StringComparison.Ordinal);
        Assert.Contains("\"A\",\"New\"", csv, StringComparison.Ordinal);
        var runs = await client.GetFromJsonAsync<JsonElement>("/api/runs?status=succeeded&page=1&pageSize=2");
        Assert.Equal(1, runs.GetProperty("total").GetInt32());
        foreach (var url in new[] { "/api/runs", path + "/logs", $"{path}/sets/{setId}/changes" })
        {
            using var invalidPage = await client.GetAsync(url + "?pageSize=201");
            Assert.Equal(HttpStatusCode.UnprocessableEntity, invalidPage.StatusCode);
        }
        foreach (var url in new[] { "/api/runs?status=invalide", $"{path}/sets/{setId}/changes?type=17",
            $"{path}/sets/{setId}/changes.csv?type=invalide" })
        {
            using var invalidFilter = await client.GetAsync(url);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, invalidFilter.StatusCode);
        }

        using var cancel = await client.PostAsync(path + "/cancel", null);
        Assert.Equal(HttpStatusCode.Conflict, cancel.StatusCode);
        using var missingStream = await client.GetAsync($"/api/runs/{Guid.NewGuid()}/stream");
        Assert.Equal(HttpStatusCode.NotFound, missingStream.StatusCode);
    }

    /// <summary>Vérifie les réponses pour des identifiants non présents dans le magasin.</summary>
    private static async Task CheckNotFoundAsync(HttpClient client, string path, Guid setId)
    {
        using var missingUpdate = await client.PutAsJsonAsync(path, new Project(), Wire);
        Assert.Equal(HttpStatusCode.NotFound, missingUpdate.StatusCode);
        using var missingCopy = await client.PostAsJsonAsync(path + "/duplicate", new { name = "absent" });
        Assert.Equal(HttpStatusCode.NotFound, missingCopy.StatusCode);
        using var missingPreview = await client.PostAsync($"{path}/sets/{setId}/preview", null);
        Assert.Equal(HttpStatusCode.NotFound, missingPreview.StatusCode);
        using var missingRun = await client.PostAsJsonAsync(path + "/run", new { });
        Assert.Equal(HttpStatusCode.NotFound, missingRun.StatusCode);
    }

    /// <summary>Vérifie la demande d’annulation via l’API.</summary>
    private static async Task CheckCancellationAsync(HttpClient client, Project project)
    {
        var waiting = project with { Name = "projet bloqué", Sets = [project.Sets[0] with { Sql = "lecture en attente" }] };
        using var created = await client.PostAsJsonAsync("/api/projects", waiting, Wire);
        var location = created.Headers.Location!.ToString();
        using var start = await client.PostAsJsonAsync(location + "/run", new { });
        Assert.Equal(HttpStatusCode.Accepted, start.StatusCode);
        var run = start.Headers.Location!.ToString();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var live = await client.GetAsync(run + "/stream", HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        using var conflict = await client.PostAsJsonAsync(location + "/run", new { });
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        using var cancelled = await client.PostAsync(run + "/cancel", null, timeout.Token);
        Assert.Equal(HttpStatusCode.Accepted, cancelled.StatusCode);
        Assert.Contains("cancelled", await live.Content.ReadAsStringAsync(timeout.Token), StringComparison.Ordinal);
    }

    /// <summary>Vérifie l’export et les données autorisées dans la réponse.</summary>
    private static async Task CheckBulkExportAsync(HttpClient client, Project project)
    {
        var large = project with { Name = "projet volumineux", Sets = [project.Sets[0] with { Sql = "export complet" }] };
        using var created = await client.PostAsJsonAsync("/api/projects", large, Wire);
        var location = created.Headers.Location!.ToString();
        var definition = await created.Content.ReadFromJsonAsync<JsonElement>();
        var setId = definition.GetProperty("sets")[0].GetProperty("id").GetGuid();
        using var preview = await client.PostAsync($"{location}/sets/{setId}/preview", null);
        Assert.Equal(10, (await preview.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("rows").GetArrayLength());
        await CheckPreviewLimitsAsync(client, large);
        using var start = await client.PostAsJsonAsync(location + "/run", new { });
        var run = start.Headers.Location!.ToString();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        Assert.Contains("run-completed", await client.GetStringAsync(run + "/stream", timeout.Token), StringComparison.Ordinal);
        var detail = await client.GetFromJsonAsync<JsonElement>(run, timeout.Token);
        var executionSet = detail.GetProperty("sets")[0].GetProperty("id").GetGuid();
        var csv = await client.GetStringAsync($"{run}/sets/{executionSet}/changes.csv", timeout.Token);
        Assert.Equal(202, csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Contains("'=clé", csv, StringComparison.Ordinal);
    }

    /// <summary>Vérifie les limites de lecture de l’aperçu (25, 100, 250, toutes) et le refus des autres valeurs.</summary>
    private static async Task CheckPreviewLimitsAsync(HttpClient client, Project project)
    {
        // La source de test fournit 201 lignes.
        foreach (var (limit, rows, truncated) in new[] { (25, 25, true), (100, 100, true), (250, 201, false), (0, 201, false) })
        {
            using var response = await client.PostAsJsonAsync("/api/projects/preview", new { project, set = project.Sets[0], limit }, Wire);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var sample = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(rows, sample.GetProperty("rows").GetArrayLength());
            Assert.Equal(truncated, sample.GetProperty("truncated").GetBoolean());
            Assert.Equal(limit, sample.GetProperty("limit").GetInt32());
        }

        using var refused = await client.PostAsJsonAsync("/api/projects/preview", new { project, set = project.Sets[0], limit = 7 }, Wire);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
    }

    /// <summary>Vérifie la traduction des erreurs attendues en problèmes publics.</summary>
    private static async Task CheckServiceErrorsAsync(HttpClient client)
    {
        using var error = await client.GetAsync("/verification/erreur");
        Assert.Equal(HttpStatusCode.InternalServerError, error.StatusCode);
        Assert.DoesNotContain("valeur-fictive", await error.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        using var invalid = await client.GetAsync("/verification/requete");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var cancelled = await client.GetAsync("/verification/annulation");
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
    }

    /// <summary>Obtient le jeton et le cookie requis pour les écritures du client de test.</summary>
    private static async Task SetCsrfAsync(HttpClient client)
    {
        using var csrf = await client.GetAsync("/api/antiforgery");
        var cookie = Assert.Single(csrf.Headers.GetValues("Set-Cookie")).Split(';')[0];
        var token = await csrf.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Add("Cookie", cookie);
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", token.GetProperty("token").GetString());
    }

    /// <summary>Fournit une source déterministe pour les tests HTTP du service.</summary>
    private sealed class TestSource : IRowSource
    {
        /// <summary>Fournit le lecteur déterministe utilisé par le scénario HTTP.</summary>
        public async Task<IRowReader> OpenAsync(SourceSettings source, SyncSet definition, CancellationToken cancellationToken)
        {
            if (definition.Sql == "lecture en attente")
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }

            if (definition.Sql == "aperçu refusé")
            {
                throw new SourceQueryException();
            }

            return new Reader(definition.Sql == "aperçu avec doublon", definition.Sql == "export complet");
        }

        /// <summary>Simule le contrôle de connexion dans le scénario de service.</summary>
        public Task TestConnectionAsync(SourceSettings source, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    /// <summary>Lit le jeu de lignes d’essai sans connexion à un fournisseur externe.</summary>
    private sealed class Reader(bool duplicate, bool bulk) : IRowReader
    {
        /// <summary>Schéma fixe annoncé par le lecteur de test.</summary>
        public IReadOnlyList<string> Columns { get; } = ["id", "name"];

        /// <summary>Énumère les lignes prévues par le scénario.</summary>
        public async IAsyncEnumerable<RowSnapshot> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            yield return new RowSnapshot([new("id", bulk ? "=clé" : "A"), new("name", duplicate ? null : "Exemple")]);
            if (bulk)
            {
                for (var index = 1; index <= 200; index++)
                {
                    yield return new RowSnapshot([new("id", index), new("name", "Exemple")]);
                }
            }
            else if (duplicate)
            {
                yield return new RowSnapshot([new("id", "A"), new("name", "Deux")]);
            }
        }

        /// <summary>Termine la lecture sans connexion externe à libérer.</summary>
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    /// <summary>Simule les résultats Parcours pour les opérations du service.</summary>
    private sealed class TestTarget : IParcoursClient
    {
        /// <summary>Retourne le résultat du contrôle de connexion prévu par le faux client.</summary>
        public Task<ApiOutcome> TestConnectionAsync(TargetSettings target, CancellationToken cancellationToken) =>
            Task.FromResult(new ApiOutcome(ApiOutcomeKind.Updated, 200));

        /// <summary>Simule la réponse cible d’une opération unitaire dans le test.</summary>
        public Task<ApiOutcome> SendAsync(TargetSettings target, ParcoursRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(new ApiOutcome(ApiOutcomeKind.Created, 201));

        /// <summary>Simule les réponses du lot dans le scénario du service.</summary>
        public Task<IReadOnlyList<ApiOutcome>> SendBatchAsync(
            TargetSettings target, ParcoursRequest request, int count, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ApiOutcome>>(Enumerable.Repeat(new ApiOutcome(ApiOutcomeKind.Created, 200), count).ToArray());
    }
}
