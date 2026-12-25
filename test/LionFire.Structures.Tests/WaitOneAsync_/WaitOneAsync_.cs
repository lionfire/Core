using LionFire.Threading;
using System;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace WaitOneAsync_;

public class _WaitOneAsync
{
    static readonly TimeSpan Soon = TimeSpan.FromSeconds(20);

    [Fact]
    public async Task IsTrueWhenTheHandleIsSetAlready()
    {
        using var handle = new ManualResetEvent(true);
        Assert.True(await handle.WaitOneAsync().WaitAsync(Soon));
        Assert.True(await handle.WaitOneAsync(0).WaitAsync(Soon));
    }

    [Fact]
    public async Task WaitsUntilTheHandleIsSet()
    {
        using var handle = new ManualResetEvent(false);
        var waiting = handle.WaitOneAsync();
        await Task.Delay(50);
        Assert.False(waiting.IsCompleted);

        handle.Set();
        Assert.True(await waiting.WaitAsync(Soon));
    }

    [Fact]
    public async Task IsFalseWhenTheTimeIsUp()
    {
        using var handle = new ManualResetEvent(false);
        Assert.False(await handle.WaitOneAsync(20).WaitAsync(Soon));
        Assert.False(await handle.WaitOneAsync(0).WaitAsync(Soon));
        Assert.False(await handle.WaitOneAsync(TimeSpan.FromMilliseconds(20), CancellationToken.None).WaitAsync(Soon));
    }

    [Fact]
    public async Task CanBeCancelled()
    {
        using var handle = new ManualResetEvent(false);
        using var cancel = new CancellationTokenSource();
        var waiting = new[] { handle.WaitOneAsync(cancel.Token), handle.WaitOneAsync(60_000, cancel.Token), handle.WaitOneAsync(TimeSpan.FromMinutes(1), cancel.Token) };
        cancel.Cancel();
        foreach (var one in waiting) await Assert.ThrowsAnyAsync<OperationCanceledException>(() => one.WaitAsync(Soon));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => handle.WaitOneAsync(cancel.Token).WaitAsync(Soon));
    }

    [Fact]
    public async Task EachSignalOfAnAutoResetEventEndsOneWait()
    {
        using var handle = new AutoResetEvent(false);
        var first = handle.WaitOneAsync();
        var second = handle.WaitOneAsync();

        handle.Set();
        await Task.WhenAny(first, second).WaitAsync(Soon);
        await Task.Delay(50);
        Assert.NotEqual(first.IsCompleted, second.IsCompleted);

        handle.Set();
        Assert.Equal(new[] { true, true }, await Task.WhenAll(first, second).WaitAsync(Soon));
    }

    [Fact]
    public async Task AWaitThatIsOverTakesNoLaterSignal()
    {
        using var handle = new AutoResetEvent(false);
        Assert.False(await handle.WaitOneAsync(20).WaitAsync(Soon));
        using var cancel = new CancellationTokenSource();
        var cancelled = handle.WaitOneAsync(cancel.Token);
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled.WaitAsync(Soon));
        await Task.Delay(50);

        handle.Set();
        Assert.True(await handle.WaitOneAsync(5_000).WaitAsync(Soon));
    }

    // FrameworkHostBase waits like this, and disposes the source as soon as it has cancelled it
    [Fact]
    public async Task WaitsForTheHandleOfACancellationToken()
    {
        var source = new CancellationTokenSource();
        var waiting = source.Token.WaitHandle.WaitOneAsync();
        source.Cancel();
        source.Dispose();
        Assert.True(await waiting.WaitAsync(Soon));
    }
}
