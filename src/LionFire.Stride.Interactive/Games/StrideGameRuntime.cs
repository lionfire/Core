using LionFire.Stride_.Core;
using LionFire.Stride_.Runtime;
using Microsoft.Extensions.DependencyInjection;
using Stride.Core.Serialization.Contents;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace LionFire.Stride3D;

/// <summary>
/// <see cref="IStrideRuntime"/> over the interactive <see cref="Stride.Engine.Game"/> that <see cref="StrideGameService"/>
/// already runs, for clients. (The headless counterpart, <see cref="StrideRuntimeServer"/>, runs its own loop.)
/// </summary>
/// <remarks>
/// The game's lifetime belongs to <see cref="StrideGameService"/>, so starting and stopping this does nothing to it.
/// Create it only after <see cref="StrideGameService.Ready"/> completes.
/// </remarks>
public class StrideGameRuntime : IStrideRuntime
{
    private readonly IServiceProvider serviceProvider;
    private readonly StrideGameService gameService;
    private readonly CancellationTokenSource started = new();

    public StrideGameRuntime(IServiceProvider serviceProvider, StrideGameService gameService)
    {
        if (!gameService.Ready.IsCompletedSuccessfully) throw new InvalidOperationException($"{nameof(StrideGameService)} is not ready: its scene has not loaded.");

        this.serviceProvider = serviceProvider;
        this.gameService = gameService;
        StrideServices = new InheritingServiceRegistry(gameService.Game.Services);
        started.Cancel(); // The game is already running.
    }

    public ContentManager Content => gameService.Game.Content;

    public InheritingServiceRegistry StrideServices { get; }

    /// <summary>Cancelled means started, as in the headless runtime.</summary>
    public CancellationToken IsStarted => started.Token;

    /// <summary>Unused: the game drives its own loop. See <see cref="StrideGameService.Frame"/>.</summary>
    public Action RunCallback { get; set; } = () => { };

    public Task Load() => gameService.Ready;

    public T? GetService<T>() where T : class => StrideServices.GetService<T>() ?? serviceProvider.GetService<T>();

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
