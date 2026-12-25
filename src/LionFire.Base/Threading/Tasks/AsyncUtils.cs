using System;
using System.Threading;
using System.Threading.Tasks;

namespace LionFire.Threading;

public static class AsyncUtils
{
    /// <summary>
    /// Wait for a handle without keeping a thread busy. The thread pool does the waiting, so this is not for a <see cref="Mutex"/>, which belongs
    /// to the thread that got it.
    /// </summary>
    /// <returns>True when the handle was set, false when the time was up first. Cancelling cancels the task.</returns>
    public static Task<bool> WaitOneAsync(this WaitHandle handle, int millisecondsTimeout = Timeout.Infinite, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested) return Task.FromCanceled<bool>(cancellationToken);

        // Whatever is first decides: the handle, the time or the cancellation. What waits for the task runs elsewhere, not in the thread that watches handles.
        var outcome = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var watch = ThreadPool.RegisterWaitForSingleObject(handle, (_, timeIsUp) => outcome.TrySetResult(!timeIsUp), null, millisecondsTimeout, executeOnlyOnce: true);
        var cancellation = cancellationToken.Register(() => outcome.TrySetCanceled(cancellationToken), useSynchronizationContext: false);

        return CleanUpAfter();

        async Task<bool> CleanUpAfter()
        {
            using (cancellation)
            {
                try { return await outcome.Task.ConfigureAwait(false); }
                finally { watch.Unregister(null); }
            }
        }
    }

    /// <inheritdoc cref="WaitOneAsync(WaitHandle, int, CancellationToken)"/>
    public static Task<bool> WaitOneAsync(this WaitHandle handle, TimeSpan timeout, CancellationToken cancellationToken)
        => WaitOneAsync(handle, (int)timeout.TotalMilliseconds, cancellationToken);

    /// <inheritdoc cref="WaitOneAsync(WaitHandle, int, CancellationToken)"/>
    public static Task<bool> WaitOneAsync(this WaitHandle handle, CancellationToken cancellationToken)
        => WaitOneAsync(handle, Timeout.Infinite, cancellationToken);
}
