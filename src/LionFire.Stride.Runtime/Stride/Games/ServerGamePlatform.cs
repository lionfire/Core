using LionFire;
using LionFire.Stride_;
using Stride.Core;
using System.Threading;

namespace Stride.Games;

public class ServerGamePlatform : ReferenceBase, IGamePlatformEx
//, IGraphicsDeviceFactory
{
    #region Dependencies

    public ILogger<ServerGamePlatform> Logger { get; }

    #endregion

    #region Parameters

    public string DefaultAppDirectory => throw new NotImplementedException();

    /// <summary>As often as physics (<see cref="LionFire.Stride_.Runtime.StrideServerConfig.PhysicsSimulationRate"/>): between its steps nothing moves.</summary>
    /// <remarks>For comparison: https://diamondlobby.com/server-tick-rates/</remarks>
    public double TicksPerSecond { get; set; } = LionFire.Stride_.Runtime.StrideServerConfig.PhysicsSimulationRate;

    /// <summary>Whether to go on at once instead of waiting for the clock.</summary>
    internal Func<bool> IsUnclocked { get; set; } = () => false;

    #endregion

    #region Lifecycle

    public ServerGamePlatform(ILogger<ServerGamePlatform> logger)
    {
        Logger = logger;
    }

    protected override void Destroy()
    {
    }

    public bool IsBlockingRun { get; set; } = true;

    internal Action InitCallback;

    /// <summary>
    /// The Server or Window main loop repeatedly invokes this.
    /// </summary>
    public Action RunCallback { get; set; }

    internal Action ExitCallback;
    internal bool Exiting;

    private void OnRunStarting()
    {
        PeriodicTimer = new PeriodicTimer(TimeSpan.FromSeconds(1.0 / TicksPerSecond));
    }

    [Blocking]
    public async void Run(GameContext gameContext)
    {
        OnRunStarting();
        // Initialize the init callback
        //InitCallback();

        var context = gameContext;
        if (context.IsUserManagingRun)
        {
            context.SetRunCallback(RunCallback);
            context.SetExitCallback(ExitCallback);
        }
        else
        {
            try
            {
                while (true)
                {
                    if (IsUnclocked()) await Task.Yield();
                    else await PeriodicTimer.WaitForNextTickAsync();
                    if (Exiting)
                    {
                        Destroy();
                        return;
                    }

                    RunCallback();
                }
            }
            finally
            {
                ExitCallback?.Invoke();
            }
        }
    }
    PeriodicTimer PeriodicTimer;

    /// <summary>The loop in <see cref="Run"/> ends instead of ticking again.</summary>
    public void Exit() => Exiting = true;
    #endregion

    #region Stubs for headless

    public GameWindow MainWindow => null;


    public GameWindow CreateWindow(GameContext gameContext = null)
    {
        return null;
    }

    #endregion

}
