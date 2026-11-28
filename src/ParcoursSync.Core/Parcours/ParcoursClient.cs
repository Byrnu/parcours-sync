using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Security;

namespace ParcoursSync.Core.Parcours;

/// <summary>Appelle la v1 publique et convertit les réponses en résultats sans données sensibles.</summary>
public sealed partial class ParcoursClient(IHttpClientFactory factory) : IParcoursClient
{
    /// <summary>Nom du client HTTP enregistré dans le conteneur de services.</summary>
    internal const string ClientName = "ParcoursSync.Parcours";
    /// <summary>Clé de requête utilisée pour transmettre au handler le débit et le nombre de tentatives.</summary>
    internal static readonly HttpRequestOptionsKey<ParcoursRequestContext> TransportContext = new(ClientName);
    /// <summary>Chemin public utilisé pour vérifier la disponibilité de l’API v1.</summary>
    private const string OpenApi = "/api/v1/openapi.json";
    /// <summary>Chemin de lecture utilisé pour vérifier la clé API.</summary>
    private const string AuthProbe = "/api/v1/sites?limit=1";
    /// <summary>Taille maximale lue pour un corps de réponse.</summary>
    private const int ResponseLimit = 4 * 1024 * 1024;
    /// <summary>Résultat fatal associé à une origine ou un chemin refusé.</summary>
    private static readonly ApiOutcome InvalidTarget = new(ApiOutcomeKind.Fatal, Code: "target_invalid", Message: "La cible Parcours est invalide.");

    /// <summary>Vérifie l’OpenAPI avant de lancer la lecture authentifiée de contrôle.</summary>
    public Task<ApiOutcome> TestConnectionAsync(TargetSettings target, CancellationToken cancellationToken) =>
        SendAsync(target, new ParcoursRequest("GET", AuthProbe), cancellationToken);

    /// <summary>Valide et envoie une opération HTTP, puis classifie son résultat.</summary>
    public async Task<ApiOutcome> SendAsync(TargetSettings target, ParcoursRequest request, CancellationToken cancellationToken)
    {
        using var client = factory.CreateClient(ClientName);
        try
        {
            using var message = CreateMessage(target, request);
            using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            return await ClassifyAsync(client, target, message, response, cancellationToken);
        }
        catch (Exception failure) when (IsTransportFailure(failure, cancellationToken))
        {
            return MapTransportFailure(failure);
        }
    }

    /// <summary>Envoie le lot et remet les réponses indexées dans l’ordre des lignes.</summary>
    public async Task<IReadOnlyList<ApiOutcome>> SendBatchAsync(
        TargetSettings target, ParcoursRequest request, int count, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        using var client = factory.CreateClient(ClientName);
        try
        {
            using var message = CreateMessage(target, request);
            using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var outcome = await ClassifyAsync(client, target, message, response, cancellationToken);
                return Enumerable.Repeat(outcome, count).ToArray();
            }

            using var content = await TryReadJsonAsync(response, cancellationToken);
            return DecodeBatch(content, count, (int)response.StatusCode, Attempts(message));
        }
        catch (Exception failure) when (IsTransportFailure(failure, cancellationToken))
        {
            return Enumerable.Repeat(MapTransportFailure(failure), count).ToArray();
        }
    }

    /// <summary>Vérifie l’origine et le chemin, puis prépare le message avec son contexte de transport.</summary>
    private static HttpRequestMessage CreateMessage(TargetSettings target, ParcoursRequest request)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(request);
        if (!Uri.TryCreate(target.BaseUrl, UriKind.Absolute, out var origin) ||
            (origin.Scheme != Uri.UriSchemeHttps && !(origin.Scheme == Uri.UriSchemeHttp && origin.IsLoopback)) ||
            !string.IsNullOrEmpty(origin.UserInfo) ||
            !request.Path.StartsWith("/api/v1/", StringComparison.Ordinal) ||
            request.Path.Contains('\\', StringComparison.Ordinal) ||
            !Uri.TryCreate(origin, request.Path, out var url) ||
            !url.AbsolutePath.StartsWith("/api/v1/", StringComparison.Ordinal) ||
            url.GetLeftPart(UriPartial.Authority) != origin.GetLeftPart(UriPartial.Authority))
        {
            throw new InvalidOperationException("La cible Parcours est invalide.");
        }

        var token = SecretReference.Resolve(target.ApiKey);
        if (string.IsNullOrWhiteSpace(token) || token.Any(char.IsWhiteSpace))
        {
            throw new InvalidOperationException("La clé de la cible Parcours est invalide.");
        }

        var message = new HttpRequestMessage(new HttpMethod(request.Method), url);
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        message.Options.Set(TransportContext, new ParcoursRequestContext(target.RequestsPerMinute));
        if (request.Body is { } body)
        {
            message.Content = new StringContent(body.GetRawText(), Encoding.UTF8, "application/json");
        }

        return message;
    }

    /// <summary>Convertit le statut et les codes API admissibles en résultat publiable.</summary>
    private static async Task<ApiOutcome> ClassifyAsync(
        HttpClient client, TargetSettings target, HttpRequestMessage request, HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var status = (int)response.StatusCode;
        var attempts = Attempts(request);
        if (response.IsSuccessStatusCode)
        {
            return new ApiOutcome(status == 201 ? ApiOutcomeKind.Created : ApiOutcomeKind.Updated, status, Attempts: attempts);
        }

        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return new ApiOutcome(ApiOutcomeKind.Fatal, status, "target_auth_failed", "La clé ou ses portées ont été refusées.", attempts);
        }

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            using var probe = CreateMessage(target, new ParcoursRequest("GET", OpenApi));
            using var probeResponse = await client.SendAsync(probe, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (probeResponse.StatusCode == HttpStatusCode.NotFound)
            {
                return new ApiOutcome(ApiOutcomeKind.Fatal, status, "target_api_disabled", "L'API publique Parcours est indisponible.", attempts);
            }
        }

        if (response.StatusCode == HttpStatusCode.TooManyRequests || status >= 500 || status == 408)
        {
            return new ApiOutcome(ApiOutcomeKind.Failed, status, "target_unavailable", "La cible n'a pas terminé l'appel.", attempts);
        }

        using var content = await TryReadJsonAsync(response, cancellationToken);
        var code = content is null ? null : ReadString(content.RootElement, "code");
        return new ApiOutcome(ApiOutcomeKind.Rejected, status, SafeCode(code), "Parcours a refusé l'appel.", attempts);
    }

    /// <summary>Valide les index et associe un résultat à chaque ligne attendue.</summary>
    private static ApiOutcome[] DecodeBatch(JsonDocument? document, int count, int status, int attempts)
    {
        var invalid = new ApiOutcome(ApiOutcomeKind.Failed, status, "batch_invalid_response", "La réponse du lot est incomplète ou invalide.", attempts);
        var results = new ApiOutcome[count];
        Array.Fill(results, invalid);
        if (document is null)
        {
            return results;
        }

        var root = document.RootElement;
        var items = root.ValueKind == JsonValueKind.Array ? root : ReadArray(root, "items", "results");
        if (items.ValueKind != JsonValueKind.Array || items.GetArrayLength() != count)
        {
            return results;
        }

        var visited = new HashSet<int>();
        foreach (var item in items.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("index", out var indexJson) ||
                indexJson.ValueKind != JsonValueKind.Number || !indexJson.TryGetInt32(out var index) ||
                index < 0 || index >= count || !visited.Add(index))
            {
                Array.Fill(results, invalid);
                return results;
            }

            results[index] = (ReadString(item, "outcome") ?? ReadString(item, "status")) switch
            {
                "created" => new ApiOutcome(ApiOutcomeKind.Created, status, Attempts: attempts),
                "updated" => new ApiOutcome(ApiOutcomeKind.Updated, status, Attempts: attempts),
                "unchanged" => new ApiOutcome(ApiOutcomeKind.Unchanged, status, Attempts: attempts),
                "rejected" => new ApiOutcome(ApiOutcomeKind.Rejected, status, SafeCode(ReadString(item, "code")),
                    "Parcours a refusé la ligne.", attempts),
                _ => invalid,
            };
        }

        return results;
    }

    /// <summary>Extrait la collection des résultats d’une réponse groupée.</summary>
    private static JsonElement ReadArray(JsonElement root, string primary, string secondary)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return default;
        }

        return root.TryGetProperty(primary, out var items) || root.TryGetProperty(secondary, out items) ? items : default;
    }

    /// <summary>Lit une chaîne admissible sans accepter un type JSON inattendu.</summary>
    private static string? ReadString(JsonElement json, string name) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>Limite les codes API exposés à un format contrôlé.</summary>
    private static string SafeCode(string? code) =>
        code is not null && code.Length <= 96 && CodePattern().IsMatch(code) ? code : "target_rejected";

    /// <summary>Lit et analyse la réponse dans la limite configurée de taille.</summary>
    private static async Task<JsonDocument?> TryReadJsonAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        JsonDocument? result;
        try
        {
            await response.Content.LoadIntoBufferAsync(ResponseLimit, cancellationToken);
            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            result = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);
        }
        catch (Exception error) when (error is JsonException or HttpRequestException)
        {
            return null;
        }

        return result;
    }

    /// <summary>Obtient le nombre de tentatives enregistré par le handler.</summary>
    private static int Attempts(HttpRequestMessage message) =>
        message.Options.TryGetValue(TransportContext, out var context) ? Math.Max(1, context.Attempts) : 1;

    /// <summary>Distingue les erreurs de transport des annulations demandées par l’appelant.</summary>
    private static bool IsTransportFailure(Exception failure, CancellationToken cancellationToken) =>
        failure is HttpRequestException or InvalidOperationException or FormatException or Polly.Timeout.TimeoutRejectedException ||
        (failure is OperationCanceledException && !cancellationToken.IsCancellationRequested);

    /// <summary>Produit un résultat de transport sans corps HTTP ni détail sensible.</summary>
    private static ApiOutcome MapTransportFailure(Exception failure) =>
        failure is InvalidOperationException or FormatException ? InvalidTarget :
            new ApiOutcome(ApiOutcomeKind.Failed, Code: "target_unavailable", Message: "La cible n'a pas répondu.");

    /// <summary>Reconnaît les codes techniques qui peuvent être conservés dans l’historique.</summary>
    [GeneratedRegex(@"\A[a-z][a-z0-9_-]*(?:\.[a-z][a-z0-9_-]*)+\z", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();
}
