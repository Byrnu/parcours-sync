using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace ParcoursSync.Core.Parcours;

/// <summary>Câble le client HTTP et sa politique commune aux deux hôtes.</summary>
public static class ParcoursServices
{
    /// <summary>Enregistre le client HTTP et les services de limitation partagés.</summary>
    public static IServiceCollection AddParcoursClient(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ParcoursThrottle>();
        services.AddTransient<ParcoursRateHandler>();
        services.TryAddTransient<IParcoursClient, ParcoursClient>();
        var client = services.AddHttpClient(ParcoursClient.ClientName, options => options.Timeout = TimeSpan.FromMinutes(2))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });

        client.AddResilienceHandler("parcours-retry", builder =>
        {
            var retry = new HttpRetryStrategyOptions
            {
                MaxRetryAttempts = 2,
                Delay = TimeSpan.FromMilliseconds(250),
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                ShouldRetryAfterHeader = true,
                OnRetry = arguments =>
                {
                    arguments.Outcome.Result?.Dispose();
                    return default;
                },
            };
            retry.DisableFor(HttpMethod.Post, HttpMethod.Patch);
            builder.AddRetry(retry);
        });

        client.AddHttpMessageHandler<ParcoursRateHandler>();
        return services;
    }
}
