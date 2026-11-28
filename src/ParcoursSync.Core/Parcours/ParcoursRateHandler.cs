namespace ParcoursSync.Core.Parcours;

/// <summary>Applique le débit et la stratégie de reprise aux requêtes HTTP du client Parcours.</summary>
internal sealed class ParcoursRateHandler(ParcoursThrottle throttle) : DelegatingHandler
{
    /// <summary>Applique le quota et rejoue les opérations admissibles après un échec temporaire.</summary>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Options.TryGetValue(ParcoursClient.TransportContext, out var context) &&
            request.RequestUri is { } origin && request.Headers.Authorization?.Parameter is { } token)
        {
            await throttle.WaitAsync(origin, token, context.RequestsPerMinute, cancellationToken);
            context.Attempts++;
        }

        return await base.SendAsync(request, cancellationToken);
    }
}
