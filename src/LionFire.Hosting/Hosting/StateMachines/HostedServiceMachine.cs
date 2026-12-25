using LionFire.StateMachines.Class;
using Nito.AsyncEx;
using System.Threading;

namespace LionFire.Hosting;

//public interface IWaitForHostedState
//{
//    Task WaitFor<TState>(TState state, CancellationToken cancellationToken = default);
//}

public abstract class HostedServiceMachine<TConcrete> : IHostedService
{
    StateMachineState<HostedServiceState, HostedServiceTransitions, TConcrete> sm;

    public HostedServiceMachine()
    {
        sm = new StateMachineState<HostedServiceState, HostedServiceTransitions, TConcrete>((TConcrete)(object)this);
    }

    private readonly AsyncManualResetEvent mre = new();

    #region WaitForStarted

    public async Task WaitForStarted() => await mre.WaitAsync();
    public async Task WaitForStarted(CancellationToken cancellationToken) => await mre.WaitAsync(cancellationToken);
    /// <summary>Returns when the time is up, whether it has started or not.</summary>
    public async Task WaitForStarted(TimeSpan timeout, CancellationToken cancellationToken)
    {
        try { await mre.WaitAsync(cancellationToken).WaitAsync(timeout); }
        catch (TimeoutException) { }
    }
    /// <inheritdoc cref="WaitForStarted(TimeSpan, CancellationToken)"/>
    public Task WaitForStarted(TimeSpan timeout) => WaitForStarted(timeout, CancellationToken.None);

    #endregion

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        mre.Reset();
        sm.Transition(HostedServiceTransitions.Start);
        await OnStartAsync(cancellationToken);
        mre.Set();
        sm.Transition(HostedServiceTransitions.Started);
    }

    protected abstract Task OnStartAsync(CancellationToken cancellationToken);
    protected abstract Task OnStopAsync(CancellationToken cancellationToken);

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        mre.Reset();
        sm.Transition(HostedServiceTransitions.Stop);
        await OnStopAsync(cancellationToken);
        sm.Transition(HostedServiceTransitions.Stopped);
    }
}
