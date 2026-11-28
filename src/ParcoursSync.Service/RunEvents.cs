using System.Collections.Concurrent;
using System.Threading.Channels;
using ParcoursSync.Core.Engine;

namespace ParcoursSync.Service;

/// <summary>Diffuse la progression aux abonnés SSE actifs.</summary>
public sealed class RunEvents : IRunObserver
{
    /// <summary>Abonnements actifs utilisés pour diffuser la progression en mémoire.</summary>
    private readonly ConcurrentDictionary<Guid, Subscription> _subscriptions = new();

    /// <summary>Abonne un lecteur à la progression d’une exécution.</summary>
    public Subscription Subscribe(Guid runId)
    {
        var id = Guid.NewGuid();
        var subscription = new Subscription(runId, () => _subscriptions.TryRemove(id, out _));
        _subscriptions.TryAdd(id, subscription);
        return subscription;
    }

    /// <summary>Copie l’événement aux lecteurs qui suivent l’exécution correspondante.</summary>
    public Task OnEventAsync(RunEvent update, CancellationToken cancellationToken)
    {
        foreach (var subscription in _subscriptions.Values)
        {
            if (subscription.RunId == update.Run.Id)
            {
                subscription.Writer.TryWrite(update);
                if (update.Kind == "run-completed")
                {
                    subscription.Writer.TryComplete();
                }
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>Canal borné pour un navigateur.</summary>
    public sealed class Subscription(Guid runId, Action remove) : IDisposable
    {
        /// <summary>Canal associé à un client de la progression SSE.</summary>
        private readonly Channel<RunEvent> _channel = Channel.CreateBounded<RunEvent>(new BoundedChannelOptions(64)
        {
            SingleReader = true,
            FullMode = BoundedChannelFullMode.DropOldest,
        });

        /// <summary>Exécution dont le client reçoit les événements.</summary>
        public Guid RunId { get; } = runId;
        /// <summary>Côté du canal utilisé par la réponse SSE.</summary>
        public ChannelReader<RunEvent> Reader => _channel.Reader;
        /// <summary>Côté du canal utilisé par le diffuseur d’événements.</summary>
        internal ChannelWriter<RunEvent> Writer => _channel.Writer;

        /// <summary>Retire l’abonnement et ferme le canal du lecteur.</summary>
        public void Dispose()
        {
            remove();
            Writer.TryComplete();
        }
    }
}
