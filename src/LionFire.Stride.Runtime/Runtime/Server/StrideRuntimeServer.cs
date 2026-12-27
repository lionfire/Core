using Stride.Core.Serialization.Contents;
using Stride.Engine.Design;
using Stride.Engine;
using Stride.Physics;
using Microsoft.Extensions.DependencyInjection;
using Stride.Games;
using Stride.Data;
using HeadlessPhysicsProcessor = Stride.Physics.PhysicsProcessor;

namespace LionFire.Stride_.Runtime;

public static class StrideServerConfig
{
    /// <summary>
    /// Number of simulations to run per second. Stride doesn't interpolate between them, so fewer than a screen's refresh rate shows as stutter.
    /// </summary>
    public const int PhysicsSimulationRate = 60;

    // Note: do not use TimeSpan.FromSeconds because it is less precise in calculating the time for some reason.
    public static readonly TimeSpan PhysicsFixedTimeStep = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / PhysicsSimulationRate);
}

/// <summary>
/// A context without a window. Stride's own contexts all create one, which fails on a machine without a display.
/// </summary>
public sealed class HeadlessGameContext : GameContext
{
}

public class StrideRuntimeServer : StrideRuntime<HeadlessSceneSystem>, IGameSettingsService
{

    protected override ClientOrServer ClientOrServer => ClientOrServer.Server;

    public StrideRuntimeServer(IServiceProvider serviceProvider, ILogger<StrideRuntimeServer> logger) : base(serviceProvider, logger)
    {
    }

    protected override HeadlessSceneSystem CreateSceneSystem() => new HeadlessSceneSystem(StrideServices);
    protected override EntityProcessor CreatePhysicsProcessor() => new HeadlessPhysicsProcessor();

    protected override ContentManagerLoaderSettings CreateContentManagerLoaderSettings => new ContentManagerLoaderSettings
    {
        // Ignore all references (Model, etc...)
        ContentFilter = ContentManagerLoaderSettings.NewContentFilterByType()
    };

    protected override GameContext CreateGameContext() => new HeadlessGameContext();
    protected override IGamePlatformEx CreateGamePlatform() => ActivatorUtilities.CreateInstance<ServerGamePlatform>(ServiceProvider);

    public GameSettings Settings { get; set; } = new();

    protected override void OnConstructed()
    {

        #region REVIEW - this is from MultiplayerExample.Game GameAppServer.cs.  Compare with Stride.Games.dll

        // Initialize assets
        //if (_initializeDatabase)
        {
            //DatabaseFileProvider = InitializeAssetDatabase(); // TODO?
            //((DatabaseFileProviderService)_services.GetService<IDatabaseFileProviderService>()).FileProvider = _databaseFileProvider; // TODO?

            if (Content.Exists(GameSettings.AssetUrl))  // TODO: maybe server needs its own GameSettings asset url?
            {
                Settings = Content.Load<GameSettings>(GameSettings.AssetUrl);
            }
            else
            {
                Settings = new GameSettings();
                //Settings.GetOrCreateConfiguration<NavigationSettings>();
            }
            StrideServices.AddService<IGameSettingsService>(this);
        }
        // Run server at a fixed rate, set manually via _physicGameTime.
        // Stride 4.4 flattened GameSettings.Configurations into a list (no per-platform overrides);
        // GetOrCreateConfiguration edits the existing entry or adds one.
        var physicsSettings = Settings.GetOrCreateConfiguration<PhysicsSettings>();
        physicsSettings.Flags = PhysicsEngineFlags.ContinuousCollisionDetection;
        physicsSettings.FixedTimeStep = (float)StrideServerConfig.PhysicsFixedTimeStep.TotalSeconds;
        physicsSettings.MaxTickDuration = physicsSettings.FixedTimeStep;    // Important to keep this the same as FixedTimeStep since this makes BulletPhysics simulate exactly one step per update
        #endregion
    }
    //protected override async Task LoadMainScene()
    //{
    //    Physics = new PhysicsProcessor();
    //    SceneInstance.Processors.Add(Physics);
    //}

    //void Example()
    //{
    //    //var result = Physics.Simulation.Raycast(start, end);
    //    //Console.WriteLine($"Performing raycast: {(result.Succeeded ? "hit" : "miss")}");
    //}

    #region Ticks

    /// <summary>
    /// For tests: one tick follows the other without waiting for the clock, and in each exactly one step of the physics engine passes. So a match
    /// takes only as long as the computer needs for it. Can be set while the simulation runs, but not taken back. Not for one with clients, which
    /// go by the clock.
    /// </summary>
    public bool IsUnclocked
    {
        get => isUnclocked;
        set => isUnclocked = value || (isUnclocked ? throw new InvalidOperationException("Its time is ahead of the clock.") : false);
    }
    private volatile bool isUnclocked;

    protected override void RawTickProducer()
    {
        if (isUnclocked) HeadlessRawTick(StrideServerConfig.PhysicsFixedTimeStep);
        else base.RawTickProducer();
    }

    #endregion

    public override Task Run(GameContext? context = null)
    {

        OnInitCallback(); // For Client, OnInitCallback is invoked at GameWindow.InitCallback, but we have no window so call it here
        if (gamePlatform is ServerGamePlatform serverGamePlatform)
        {
            serverGamePlatform.RunCallback = Tick;
            serverGamePlatform.IsUnclocked = () => isUnclocked;
        }

        return base.Run(context);
    }

  }
