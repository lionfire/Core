using LionFire.Hosting;
using Xunit;

namespace HostedServiceMachine_;

public class _WaitForStarted
{
    private class Service : HostedServiceMachine<Service>
    {
        public TaskCompletionSource MayStart { get; private set; } = new();
        public void Again() => MayStart = new();
        protected override Task OnStartAsync(CancellationToken cancellationToken) => MayStart.Task;
        protected override Task OnStopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(20);

    [Fact]
    public async Task WaitsUntilTheServiceHasStarted()
    {
        var service = new Service();
        Task[] waiting = [service.WaitForStarted(), service.WaitForStarted(CancellationToken.None), service.WaitForStarted(Long), service.WaitForStarted(Long, CancellationToken.None)];

        var starting = service.StartAsync(CancellationToken.None);
        await Task.Delay(Short);
        Assert.All(waiting, w => Assert.False(w.IsCompleted));

        service.MayStart.SetResult();
        await starting;
        await Task.WhenAll(waiting).WaitAsync(Long);

        await service.WaitForStarted().WaitAsync(Long); // Who asks later doesn't wait
    }

    [Fact]
    public async Task WaitsAgainAfterAStop()
    {
        var service = new Service();
        service.MayStart.SetResult();
        await service.StartAsync(CancellationToken.None);
        await service.StopAsync(CancellationToken.None);

        var waiting = service.WaitForStarted();
        await Task.Delay(Short);
        Assert.False(waiting.IsCompleted);
    }

    [Fact]
    public async Task EndsWhenCancelled()
    {
        var service = new Service();
        using var cancel = new CancellationTokenSource();
        Task[] waiting = [service.WaitForStarted(cancel.Token), service.WaitForStarted(Long, cancel.Token)];
        cancel.Cancel();
        foreach (var w in waiting) await Assert.ThrowsAnyAsync<OperationCanceledException>(() => w.WaitAsync(Long));
    }

    [Fact]
    public async Task ReturnsWhenTheTimeIsUp()
    {
        var service = new Service();
        await service.WaitForStarted(Short).WaitAsync(Long);
        await service.WaitForStarted(Short, CancellationToken.None).WaitAsync(Long);
    }
}
