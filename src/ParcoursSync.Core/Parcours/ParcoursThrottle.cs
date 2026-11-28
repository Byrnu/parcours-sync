using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace ParcoursSync.Core.Parcours;

/// <summary>Cadence partagée par origine et clé, y compris pour les nouvelles tentatives.</summary>
public sealed class ParcoursThrottle(TimeProvider clock) : IDisposable
{
    /// <summary>Conserve le délai et le verrou par origine HTTP.</summary>
    private readonly ConcurrentDictionary<string, Bucket> _buckets = new(StringComparer.Ordinal);

    /// <summary>Espace les appels d’une même origine selon le débit configuré.</summary>
    internal async Task WaitAsync(Uri origin, string token, int requestsPerMinute, CancellationToken cancellationToken)
    {
        var key = $"{origin.GetLeftPart(UriPartial.Authority)}/{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)))}";
        var bucket = _buckets.GetOrAdd(key, static _ => new Bucket());
        await bucket.Gate.WaitAsync(cancellationToken);
        try
        {
            if (bucket.LastRequest is { } last)
            {
                var interval = TimeSpan.FromMinutes(1) / Math.Clamp(requestsPerMinute, 1, 600);
                var remaining = interval - clock.GetElapsedTime(last);
                if (remaining > TimeSpan.Zero)
                {
                    await Task.Delay(remaining, clock, cancellationToken);
                }
            }

            bucket.LastRequest = clock.GetTimestamp();
        }
        finally
        {
            bucket.Gate.Release();
        }
    }

    /// <summary>Libère les verrous associés aux origines utilisées.</summary>
    public void Dispose()
    {
        foreach (var bucket in _buckets.Values)
        {
            bucket.Gate.Dispose();
        }
    }

    /// <summary>État de limitation partagé par les appels vers la même origine.</summary>
    private sealed class Bucket
    {
        /// <summary>Sérialise les demandes d’un créneau pour une origine.</summary>
        public SemaphoreSlim Gate { get; } = new(1, 1);
        /// <summary>Horodatage du dernier créneau attribué à cette origine.</summary>
        public long? LastRequest { get; set; }
    }
}
