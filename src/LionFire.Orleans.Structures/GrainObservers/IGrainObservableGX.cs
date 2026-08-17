using LionFire.Orleans_.ObserverGrains;
using LionFire.Threading;

namespace LionFire.Orleans_;

public static class IGrainObservableGX
{

    public static async Task<IAsyncDisposable> SubscribeWithRenew<TObserver, TSubscribeParameters>(this IGrainObservableG<TObserver, TSubscribeParameters> grain, TObserver subscriber, TSubscribeParameters options)
    {
        var sub = new _ObservableSubscription<TObserver, TSubscribeParameters>(grain);
        await sub.Subscribe(subscriber, options);
        return sub;
    }

    private class _ObservableSubscription<TObserver, TSubscribeParameters>
        : IAsyncDisposable
    {

        PeriodicTimer? renewTimer;
        CancellationTokenSource cts = new();

        private readonly IGrainObservableG<TObserver, TSubscribeParameters> observableGrain;
        private TObserver? subscriber;

        public _ObservableSubscription(IGrainObservableG<TObserver, TSubscribeParameters> Grain)
        {
            observableGrain = Grain;
        }

        /// <summary>Last exception thrown by a background renewal, or null. Renewals keep retrying regardless.</summary>
        public Exception? LastRenewException { get; private set; }
        public DateTime? LastRenewExceptionAt { get; private set; }
        public DateTime? LastRenewedAt { get; private set; }

        public async ValueTask Subscribe(TObserver subscriber, TSubscribeParameters options)
        {
            var timeSpan = await observableGrain.Subscribe(subscriber, options);
            this.subscriber = subscriber;
            LastRenewedAt = DateTime.UtcNow;
            if (cts.IsCancellationRequested) return;

            var renewSeconds = timeSpan.TotalSeconds - 35;
            renewSeconds = Math.Min(Math.Max(6, renewSeconds), timeSpan.TotalSeconds * 0.9);
            var renewTimeSpan = TimeSpan.FromSeconds(renewSeconds);

            if (renewTimer != null) return; // renewal loop already running for this subscription

            renewTimer = new PeriodicTimer(renewTimeSpan);
            var timer = renewTimer;
            var token = cts.Token;

            // Renewal loop. A failed renewal (e.g. the observable grain was busy and the request timed
            // out) used to end the loop silently — the lease then expired a few minutes later and the
            // subscriber stopped receiving without any signal. Now the loop survives failures and
            // simply tries again on the next tick; the observable side treats a renewal from a still
            // live subscriber as a lease refresh, and re-runs its subscribe hook only if the lease lapsed.
            Task.Run(async () =>
            {
                try
                {
                    while (await timer.WaitForNextTickAsync(token))
                    {
                        if (token.IsCancellationRequested) break;
                        try
                        {
                            await observableGrain.Subscribe(subscriber, options);
                            LastRenewedAt = DateTime.UtcNow;
                        }
                        catch (Exception ex)
                        {
                            LastRenewException = ex;
                            LastRenewExceptionAt = DateTime.UtcNow;
                        }
                    }
                }
                catch (OperationCanceledException) { }
            }).FireAndForget();
        }

        public bool IsDisposed => subscriber == null;
        public async ValueTask DisposeAsync()
        {
            renewTimer?.Dispose();
            cts.Cancel();
            var subCopy = subscriber;
            if (subCopy != null)
            {
                subscriber = default;
                await observableGrain.Unsubscribe(subCopy);
            }
        }
    }
}
