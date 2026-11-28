using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Engine;
using ParcoursSync.Core.Parcours;
using ParcoursSync.Core.Sources;

namespace ParcoursSync.Tests;

/// <summary>Vérifie le rendu des requêtes et la classification des résultats de transport.</summary>
public sealed class TransportTests
{
    /// <summary>Vérifie le rendu des marqueurs de chemin et le traitement des colonnes nulles dans le corps typé.</summary>
    [Fact]
    public void Render_PlaceholderAndNullableColumns_BuildsTypedRequest()
    {
        var row = new RowSnapshot([new("id", "A B/2"), new("name", "école"), new("date", new DateOnly(2026, 11, 17)), new("extra", null)]);
        var template = new RequestTemplate { Path = "/api/v1/sites/{id}" };

        var request = RequestRenderer.Render(template, row);

        Assert.Equal("/api/v1/sites/A%20B%2F2", request.Path);
        Assert.Equal("école", request.Body!.Value.GetProperty("name").GetString());
        Assert.Equal("2026-11-17", request.Body.Value.GetProperty("date").GetString());
        Assert.False(request.Body.Value.TryGetProperty("id", out _));
        Assert.False(request.Body.Value.TryGetProperty("extra", out _));
    }

    /// <summary>Vérifie l’échec du rendu avec un code stable lorsque la valeur d’un paramètre rend le chemin non admissible.</summary>
    [Theory]
    [InlineData(null, "path_null")]
    [InlineData("..", "path_invalid")]
    public void Render_UnsafePlaceholder_FailsWithStableCode(string? input, string code)
    {
        var row = new RowSnapshot([new("id", "A"), new("code", input)]);
        var template = new RequestTemplate { Path = "/api/v1/sites/{code}" };

        var failure = Assert.Throws<RequestRenderingException>(() => RequestRenderer.Render(template, row));

        Assert.Equal(code, failure.Code);
    }

    /// <summary>Vérifie l’origine, l’authentification et la traduction d’une réponse de création.</summary>
    [Fact]
    public async Task SendAsync_AuthenticatedWrite_UsesOriginAndMapsCreated()
    {
        using var fake = new StubHandler(request =>
        {
            Assert.Equal(new Uri("https://example.test/api/v1/sites/A"), request.RequestUri);
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Equal("jeton-fictif", request.Headers.Authorization?.Parameter);
            return new HttpResponseMessage(HttpStatusCode.Created);
        });
        using var client = new HttpClient(fake);
        var parcels = new ParcoursClient(new FixedClientFactory(client));
        var target = new TargetSettings { BaseUrl = "https://example.test", ApiKey = "jeton-fictif" };

        var result = await parcels.SendAsync(target, new ParcoursRequest("PUT", "/api/v1/sites/A"), CancellationToken.None);

        Assert.Equal(ApiOutcomeKind.Created, result.Kind);
        Assert.True(result.IsSuccess);
    }

    /// <summary>Vérifie le rétablissement de l’ordre d’entrée et le retrait des détails non publiables.</summary>
    [Fact]
    public async Task SendBatchAsync_IndexedResults_RestoresOrderAndFiltersDetail()
    {
        const string responseBody = """
            {"results":[{"index":1,"outcome":"rejected","code":"dependency.missing","detail":"valeur-confidentielle"},
                        {"index":0,"outcome":"created"}]}
            """;
        using var fake = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(responseBody, Encoding.UTF8, "application/json"),
        });
        using var client = new HttpClient(fake);
        var parcels = new ParcoursClient(new FixedClientFactory(client));
        var target = new TargetSettings { BaseUrl = "https://example.test", ApiKey = "jeton-fictif" };

        var results = await parcels.SendBatchAsync(target, new ParcoursRequest("PUT", "/api/v1/presences"), 2, CancellationToken.None);

        Assert.Equal(ApiOutcomeKind.Created, results[0].Kind);
        Assert.Equal(ApiOutcomeKind.Rejected, results[1].Kind);
        Assert.Equal("dependency.missing", results[1].Code);
        Assert.DoesNotContain("valeur-confidentielle", results[1].Message!, StringComparison.Ordinal);
    }

    /// <summary>Vérifie que le JSON déclaré dans une colonne conserve sa structure imbriquée.</summary>
    [Fact]
    public void Render_DeclaredJsonColumn_PreservesNestedValue()
    {
        var template = new RequestTemplate { Path = "/api/v1/schedule-patterns/{id}", JsonColumns = ["days"] };
        var row = new RowSnapshot([new("id", "A"), new("days", """[{"dayOfWeek":1,"periods":[]}]""")]);
        var broken = new RowSnapshot([new("id", "A"), new("days", "{")]);
        var wrongType = new RowSnapshot([new("id", "A"), new("days", 1)]);

        var body = RequestRenderer.Render(template, row).Body!.Value;

        Assert.Equal(1, body.GetProperty("days")[0].GetProperty("dayOfWeek").GetInt32());
        Assert.Equal("body_invalid_json", Assert.Throws<RequestRenderingException>(() =>
            RequestRenderer.Render(template, broken)).Code);
        Assert.Equal("body_invalid_json", Assert.Throws<RequestRenderingException>(() =>
            RequestRenderer.Render(template, wrongType)).Code);
    }

    /// <summary>Vérifie que l’échec d’ouverture de la source produit une erreur publiable.</summary>
    [Fact]
    public async Task OpenAsync_UnavailableSource_ReturnsSanitizedFailure()
    {
        var source = new SqlServerRowSource();
        var settings = new SourceSettings { ConnectionString = "chaîne-fictive-invalide" };

        var error = await Assert.ThrowsAsync<SourceUnavailableException>(() =>
            source.OpenAsync(settings, new SyncSet { Sql = "définition" }, CancellationToken.None));

        Assert.DoesNotContain("chaîne-fictive-invalide", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Vérifie le classement publiable d’un refus de connexion à la cible.</summary>
    [Fact]
    public async Task TestConnectionAsync_ConnectionRefused_ReturnsSanitizedFailure()
    {
        var source = new SqlServerRowSource();
        var settings = new SourceSettings
        {
            ConnectionString = "Server=127.0.0.1,1;Integrated Security=true;Connect Timeout=1",
        };

        var error = await Assert.ThrowsAsync<SourceUnavailableException>(() =>
            source.TestConnectionAsync(settings, CancellationToken.None));

        Assert.DoesNotContain("127.0.0.1", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Vérifie la reprise d’une requête PUT avec l’indication de délai envoyée par la cible.</summary>
    [Fact]
    public async Task SendAsync_RetryAfter_RetriesPutThroughTheRateHandler()
    {
        var calls = 0;
        using var fake = new StubHandler(_ =>
        {
            if (++calls != 1)
            {
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            var limited = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            limited.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero);
            return limited;
        });
        var services = new ServiceCollection();
        services.AddParcoursClient();
        services.AddHttpClient("ParcoursSync.Parcours").ConfigurePrimaryHttpMessageHandler(() => fake);
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IParcoursClient>();
        var target = new TargetSettings { BaseUrl = "https://example.test", ApiKey = "jeton-fictif", RequestsPerMinute = 600 };

        var result = await client.SendAsync(target, new ParcoursRequest("PUT", "/api/v1/sites/A"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Attempts);
        Assert.Equal(2, calls);
    }

    /// <summary>Vérifie qu’une opération POST indisponible n’est envoyée qu’une fois.</summary>
    [Fact]
    public async Task SendAsync_PostReturnsUnavailable_DoesNotRepeatTheWrite()
    {
        var calls = 0;
        using var fake = new StubHandler(_ =>
        {
            calls++;
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        });
        var services = new ServiceCollection();
        services.AddParcoursClient();
        services.AddHttpClient("ParcoursSync.Parcours").ConfigurePrimaryHttpMessageHandler(() => fake);
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IParcoursClient>();
        var target = new TargetSettings { BaseUrl = "https://example.test", ApiKey = "jeton-fictif" };

        var result = await client.SendAsync(target, new ParcoursRequest("POST", "/api/v1/sites"), CancellationToken.None);

        Assert.Equal(ApiOutcomeKind.Failed, result.Kind);
        Assert.Equal(1, calls);
    }

    /// <summary>Vérifie la distinction entre une ressource absente et la désactivation de l’API.</summary>
    [Theory]
    [InlineData(HttpStatusCode.OK, ApiOutcomeKind.Rejected)]
    [InlineData(HttpStatusCode.NotFound, ApiOutcomeKind.Fatal)]
    public async Task SendAsync_NotFound_DistinguishesDisabledApi(HttpStatusCode probeStatus, ApiOutcomeKind expected)
    {
        using var fake = new StubHandler(request => new HttpResponseMessage(
            request.RequestUri!.AbsolutePath.EndsWith("openapi.json", StringComparison.Ordinal)
                ? probeStatus : HttpStatusCode.NotFound));
        using var client = new HttpClient(fake);
        var parcours = new ParcoursClient(new FixedClientFactory(client));
        var target = new TargetSettings { BaseUrl = "https://example.test", ApiKey = "jeton-fictif" };

        var result = await parcours.SendAsync(target, new ParcoursRequest("PUT", "/api/v1/sites/A"), CancellationToken.None);

        Assert.Equal(expected, result.Kind);
    }

    /// <summary>Vérifie le rejet d’une réponse de lot dont les index sont ambigus.</summary>
    [Fact]
    public async Task SendBatchAsync_DuplicateIndex_RejectsEveryAmbiguousResult()
    {
        const string body = """{"items":[{"index":0,"status":"created"},{"index":0,"status":"created"}]}""";
        using var fake = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        using var client = new HttpClient(fake);
        var parcours = new ParcoursClient(new FixedClientFactory(client));

        var results = await parcours.SendBatchAsync(
            new TargetSettings { BaseUrl = "https://example.test", ApiKey = "jeton-fictif" },
            new ParcoursRequest("PUT", "/api/v1/presences"), 2, CancellationToken.None);

        Assert.All(results, outcome => Assert.Equal("batch_invalid_response", outcome.Code));
    }

    /// <summary>Vérifie le classement des erreurs sans persister leur corps brut.</summary>
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, ApiOutcomeKind.Fatal, "target_auth_failed")]
    [InlineData(HttpStatusCode.Forbidden, ApiOutcomeKind.Fatal, "target_auth_failed")]
    [InlineData(HttpStatusCode.TooManyRequests, ApiOutcomeKind.Failed, "target_unavailable")]
    [InlineData(HttpStatusCode.UnprocessableEntity, ApiOutcomeKind.Rejected, "target_rejected")]
    public async Task SendAsync_ErrorHttp_ClassifiesWithoutPersistingResponse(HttpStatusCode status, ApiOutcomeKind kind, string code)
    {
        using var fake = new StubHandler(_ => new HttpResponseMessage(status) { Content = new StringContent("valeur-fictive") });
        using var client = new HttpClient(fake);
        var parcours = new ParcoursClient(new FixedClientFactory(client));

        var outcome = await parcours.SendAsync(TestTarget(), new ParcoursRequest("PUT", "/api/v1/sites/A"), CancellationToken.None);

        Assert.Equal(kind, outcome.Kind);
        Assert.Equal(code, outcome.Code);
        Assert.DoesNotContain("valeur-fictive", outcome.Message!, StringComparison.Ordinal);
    }

    /// <summary>Vérifie la lecture authentifiée utilisée après le contrôle du contrat public.</summary>
    [Fact]
    public async Task TestConnectionAsync_UsesAuthenticatedReadProbe()
    {
        using var fake = new StubHandler(message =>
        {
            Assert.Equal(HttpMethod.Get, message.Method);
            Assert.Equal("/api/v1/sites?limit=1", message.RequestUri?.PathAndQuery);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var client = new HttpClient(fake);
        var parcours = new ParcoursClient(new FixedClientFactory(client));

        Assert.True((await parcours.TestConnectionAsync(TestTarget(), CancellationToken.None)).IsSuccess);
    }

    /// <summary>Vérifie que les destinations invalides sont rejetées avant tout transport.</summary>
    [Theory]
    [InlineData("https://example.test", "//other.test/api/v1/sites", "jeton-fictif")]
    [InlineData("http://example.test", "/api/v1/sites", "jeton-fictif")]
    [InlineData("https://example.test", "/api/v1/sites", "clé avec espaces")]
    public async Task SendAsync_InvalidDestination_RejectsBeforeSending(string origin, string path, string token)
    {
        using var fake = new StubHandler(_ => throw new InvalidDataException("L'appel invalide est parvenu au transport."));
        using var client = new HttpClient(fake);
        var parcours = new ParcoursClient(new FixedClientFactory(client));

        var result = await parcours.SendAsync(new TargetSettings { BaseUrl = origin, ApiKey = token },
            new ParcoursRequest("PUT", path), CancellationToken.None);

        Assert.True(result.IsFatal);
        Assert.Equal("target_invalid", result.Code);
    }

    /// <summary>Vérifie qu’une erreur réseau marque en échec chaque élément du lot.</summary>
    [Fact]
    public async Task SendBatchAsync_NetworkFailure_IsFailureForEveryItem()
    {
        using var fake = new StubHandler(_ => throw new HttpRequestException("socket indisponible"));
        using var client = new HttpClient(fake);
        var parcours = new ParcoursClient(new FixedClientFactory(client));

        var results = await parcours.SendBatchAsync(TestTarget(), new ParcoursRequest("PUT", "/api/v1/presences"), 2,
            CancellationToken.None);

        Assert.All(results, result => Assert.Equal(ApiOutcomeKind.Failed, result.Kind));
    }

    /// <summary>Vérifie que le caractère fatal de la réponse s’applique à tous les éléments du lot.</summary>
    [Fact]
    public async Task SendBatchAsync_FatalHttpResponse_IsFatalForEveryItem()
    {
        using var fake = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized));
        using var client = new HttpClient(fake);
        var parcours = new ParcoursClient(new FixedClientFactory(client));

        var results = await parcours.SendBatchAsync(TestTarget(), new ParcoursRequest("PUT", "/api/v1/presences"), 2,
            CancellationToken.None);

        Assert.All(results, result => Assert.True(result.IsFatal));
    }

    /// <summary>Vérifie qu’une réponse incomplète ou invalide ne confirme aucune opération ambiguë.</summary>
    [Theory]
    [InlineData("incorrect")]
    [InlineData("[]")]
    [InlineData("true")]
    [InlineData("{\"items\":[]}")]
    public async Task SendBatchAsync_IncompleteOrUnreadableResponse_DoesNotMarkSuccess(string body)
    {
        using var fake = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        using var client = new HttpClient(fake);
        var parcours = new ParcoursClient(new FixedClientFactory(client));

        var results = await parcours.SendBatchAsync(TestTarget(), new ParcoursRequest("PUT", "/api/v1/presences"), 1,
            CancellationToken.None);

        Assert.Equal("batch_invalid_response", Assert.Single(results).Code);
    }

    /// <summary>Vérifie la traduction des réponses valides en mise à jour ou état inchangé.</summary>
    [Fact]
    public async Task SendBatchAsync_ValidArray_MapsUpdateAndUnchanged()
    {
        const string json = """[{"index":0,"status":"updated"},{"index":1,"status":"unchanged"},{"index":2,"status":"inconnu"}]""";
        using var fake = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        using var client = new HttpClient(fake);
        var parcours = new ParcoursClient(new FixedClientFactory(client));

        var results = await parcours.SendBatchAsync(TestTarget(), new ParcoursRequest("PUT", "/api/v1/presences"), 3,
            CancellationToken.None);

        Assert.Equal([ApiOutcomeKind.Updated, ApiOutcomeKind.Unchanged, ApiOutcomeKind.Failed],
            results.Select(result => result.Kind));
    }

    /// <summary>Construit les paramètres fictifs de l’API cible.</summary>
    private static TargetSettings TestTarget() => new() { BaseUrl = "https://example.test", ApiKey = "jeton-fictif" };

    /// <summary>Intercepte les messages HTTP et applique la réponse prévue par le test.</summary>
    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        /// <summary>Exécute la réponse fournie par le scénario pour le message intercepté.</summary>
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }

    /// <summary>Retourne le client HTTP préconfiguré par le scénario.</summary>
    private sealed class FixedClientFactory(HttpClient client) : IHttpClientFactory
    {
        /// <summary>Retourne le client du test pour le contrat de factory HTTP.</summary>
        public HttpClient CreateClient(string name) => client;
    }
}
