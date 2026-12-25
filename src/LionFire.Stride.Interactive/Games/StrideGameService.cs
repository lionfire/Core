using LionFire.Stride3D;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Stride.Core;
using Stride.Core.Diagnostics;
using Stride.Core.IO;
using Stride.Core.Serialization.Contents;
using Stride.Core.Storage;
using Stride.Engine;
using Stride.Engine.Design;
using Stride.Engine.Network;
using Stride.Games;
using Stride.Physics;
using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace LionFire.Stride3D;


public static class GameX
{
    public static Simulation Simulation(this Game game) => game.SceneSystem.SceneInstance.GetProcessor<PhysicsProcessor>()?.Simulation;
}

/// <summary>
/// TODO:
/// - 
/// </summary>
public class StrideGameService : IHostedService
{
    #region Dependencies

    public IHostApplicationLifetime HostApplicationLifetime { get; }
    public ILogger<StrideGameService> Logger { get; }

    #endregion

    #region Lifecycle

    public StrideGameService(IHostApplicationLifetime hostApplicationLifetime, ILogger<StrideGameService> logger)
    {
        HostApplicationLifetime = hostApplicationLifetime;
        Logger = logger;
        GlobalLogger.GlobalMessageLogged += GlobalLogger_GlobalMessageLogged;

    }

    #endregion

    #region State

    public Game Game => game;
    private Game game;

    Thread? gameThread;

    /// <summary>
    /// Window title; Stride's default is the entry assembly's name. Set before the host starts.
    /// </summary>
    public string? WindowTitle { get; set; }

    /// <summary>
    /// Stride's own console output, besides what goes to the logger. Always opens a console window if the program has none, as when it's started from a shortcut.
    /// </summary>
    public ConsoleLogMode ConsoleLogMode { get; set; } = ConsoleLogMode.Always;

    /// <summary>
    /// Completes with the <see cref="Stride.Engine.Game"/> once its default scene (GameSettings.DefaultScene) is loaded,
    /// i.e. <c>Game.SceneSystem.SceneInstance</c> is set. Faults if the game fails to start.
    /// </summary>
    public Task<Game> Ready => ready.Task;
    private readonly TaskCompletionSource<Game> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Completes when the game loop exits, for whatever reason.
    /// </summary>
    public Task Finished => finished.Task;
    private readonly TaskCompletionSource finished = new(TaskCreationOptions.RunContinuationsAsynchronously);

    #region Game thread

    /// <summary>
    /// Raised once per frame on the game thread, where it's safe to touch the scene.
    /// </summary>
    public event Action? Frame;

    private readonly ConcurrentQueue<Action> frameActions = new();

    /// <summary>
    /// Runs <paramref name="action"/> on the game thread at the next frame. Callable from any thread; actions queued
    /// before the game starts run once it does.
    /// </summary>
    public Task InvokeAsync(Action action)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        frameActions.Enqueue(() =>
        {
            try { action(); completion.TrySetResult(); }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Exception in action invoked on the game thread.");
                completion.TrySetException(ex);
            }
        });
        return completion.Task;
    }

    #endregion

    #region Derived

    public Simulation Simulation => game.Simulation(); // game.SceneSystem.SceneInstance.GetProcessor<PhysicsProcessor>()?.Simulation;

    #endregion

    #endregion

    #region IHostedService

    public Task StartAsync(CancellationToken cancellationToken)
    {
        // A dedicated thread rather than the thread pool: the game loop runs for the life of the app, and on Windows the
        // window wants an STA thread.
        gameThread = new Thread(RunGame) { Name = "Stride Game", IsBackground = true };
        if (OperatingSystem.IsWindows()) gameThread.SetApartmentState(ApartmentState.STA);
        gameThread.Start();
        return Task.CompletedTask;
    }

    private void RunGame()
    {
        try
        {
            using (game = new Game())
            {
                game.ConsoleLogLevel = LogMessageType.Debug;
                game.ConsoleLogMode = ConsoleLogMode;
                game.WindowCreated += Game_WindowCreated;
                game.Script.AddTask(SignalReadyWhenSceneLoaded);
                game.Script.AddTask(PumpFrames);
                game.Run();
            }
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Stride Game failed.");
            ready.TrySetException(ex);

            // Without its game the app has no window: don't leave it running where nobody can see it.
            Environment.ExitCode = 1;
            HostApplicationLifetime.StopApplication();
        }
        finally
        {
            ready.TrySetCanceled();
            finished.TrySetResult();
            Logger.LogInformation("Stride Game finished.");
        }
    }

    private async Task SignalReadyWhenSceneLoaded()
    {
        while (game.SceneSystem.SceneInstance == null) { await game.Script.NextFrame(); }
        Logger.LogInformation("Stride Game ready: scene loaded.");
        ready.TrySetResult(game);
    }

    private async Task PumpFrames()
    {
        while (true)
        {
            // An exception escaping a script stops the whole game, so contain each callback.
            while (frameActions.TryDequeue(out var action)) { action(); }

            foreach (var handler in Frame?.GetInvocationList() ?? [])
            {
                try { ((Action)handler)(); }
                catch (Exception ex) { Logger.LogError(ex, "Exception in per-frame handler {Handler}.", handler.Method.Name); }
            }
            await game.Script.NextFrame();
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        var g = game;
        if (g == null || finished.Task.IsCompleted) return;
        g.Exit();
        try { await finished.Task.WaitAsync(cancellationToken).ConfigureAwait(false); }
        catch (OperationCanceledException) { Logger.LogWarning("The game didn't end in time. Its thread ends with the process."); }
    }

    #endregion

    #region Handlers

    private void Game_WindowCreated(object? sender, EventArgs e)
    {
        // Runs on the game thread.
        game.Window.Closing += Window_Closing;
        game.Window.AllowUserResizing = true;
        if (WindowTitle != null) game.Window.Title = WindowTitle;

        // Launched without an activation token (e.g. from a terminal or a hosted service), window managers with
        // focus-stealing prevention (KWin) open the window behind the active one. Ask for it to be raised.
        if (game.Window.NativeWindow?.NativeWindow is Stride.Graphics.SDL.Window sdlWindow)
        {
            sdlWindow.BringToFront();
        }
    }

    private void GlobalLogger_GlobalMessageLogged(ILogMessage obj)
    {
        Logger.LogInformation("[stride] [module: {module}] {message}", obj.Module, obj.Text);
    }

    private void Window_Closing(object sender, EventArgs e)
    {
        Logger.LogInformation($"Received Window Closing event from Stride.  Stopping Application.");
        HostApplicationLifetime.StopApplication();
    }

    #endregion

#if TRIAGE // TODO - was WIP?
    ConcurrentDictionary<SceneInstance, StrideServiceRegistry> sceneRegistries = new ConcurrentDictionary<SceneInstance, StrideServiceRegistry>();

    //public IServiceProvider GetServiceProvider(SceneInstance sceneInstance = null)
    //{
    //    if (sceneInstance != null)
    //    {
    //        // FUTURE: different IServiceProvider for non-default sceneInstance
    //        throw new NotImplementedException();
    //    }

    //    sceneRegistries.GetOrAdd(sceneInstance, s => new StrideSceneRegistry(s));
    //    Game.SceneSystem.SceneInstance.Services

    //}
#endif


#if UNUSED
    #region DataContext

    public object DataContext
    {
        get => dataContext;
        set
        {
            if (dataContext == value) return;
            if (dataContext != null && value != null) throw new AlreadySetException("Must first set back to null");
            dataContext = value;
        }
    }
    private object dataContext;

    #endregion
#endif
}
