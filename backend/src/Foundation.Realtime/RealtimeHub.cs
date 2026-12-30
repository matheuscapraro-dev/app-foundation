using System.Threading.Channels;

namespace Foundation.Realtime;

/// <summary>
/// Quem, nesta instância, está esperando eventos de cada empresa. Não carrega evento nenhum: só
/// acorda as conexões, que então leem do banco. Por isso perder um aviso atrasa, mas não perde dado.
/// </summary>
internal sealed class RealtimeHub(TimeProvider timeProvider)
{
    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, HashSet<Subscription>> _byTenant = [];

    public int SubscriptionCount
    {
        get
        {
            lock (_gate)
            {
                return _byTenant.Values.Sum(subscriptions => subscriptions.Count);
            }
        }
    }

    public IRealtimeSubscription Subscribe(Guid tenantId)
    {
        var subscription = new Subscription(this, tenantId, timeProvider);

        lock (_gate)
        {
            if (!_byTenant.TryGetValue(tenantId, out var subscriptions))
            {
                subscriptions = [];
                _byTenant[tenantId] = subscriptions;
            }

            subscriptions.Add(subscription);
        }

        return subscription;
    }

    public void Signal(Guid tenantId)
    {
        Subscription[] targets;

        lock (_gate)
        {
            if (!_byTenant.TryGetValue(tenantId, out var subscriptions))
            {
                return;
            }

            targets = [.. subscriptions];
        }

        foreach (var target in targets)
        {
            target.Notify();
        }
    }

    /// <summary>Acorda todo mundo. Usado quando a escuta do banco caiu e voltou: algo pode ter passado.</summary>
    public void SignalAll()
    {
        Subscription[] targets;

        lock (_gate)
        {
            targets = [.. _byTenant.Values.SelectMany(subscriptions => subscriptions)];
        }

        foreach (var target in targets)
        {
            target.Notify();
        }
    }

    private void Remove(Subscription subscription)
    {
        lock (_gate)
        {
            if (_byTenant.TryGetValue(subscription.TenantId, out var subscriptions)
                && subscriptions.Remove(subscription)
                && subscriptions.Count == 0)
            {
                _byTenant.Remove(subscription.TenantId);
            }
        }
    }

    private sealed class Subscription(RealtimeHub hub, Guid tenantId, TimeProvider timeProvider) : IRealtimeSubscription
    {
        // Capacidade 1: vários avisos seguidos viram um só "tem coisa nova", que fica guardado até
        // alguém esperar.
        private readonly Channel<bool> _signal = Channel.CreateBounded<bool>(
            new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

        public Guid TenantId { get; } = tenantId;

        public void Notify() => _signal.Writer.TryWrite(true);

        public async Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken)
        {
            using var timeoutSource = new CancellationTokenSource(timeout, timeProvider);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);

            try
            {
                if (!await _signal.Reader.WaitToReadAsync(linked.Token))
                {
                    return false;
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return false;
            }

            while (_signal.Reader.TryRead(out _))
            {
            }

            return true;
        }

        public void Dispose()
        {
            hub.Remove(this);
            _signal.Writer.TryComplete();
        }
    }
}
