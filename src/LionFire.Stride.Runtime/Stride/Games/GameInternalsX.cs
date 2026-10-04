using System;
using System.Runtime.CompilerServices;
using Stride.Games;
using Stride.Graphics;

namespace LionFire.Stride_;

// Upstream PR idea: avoid the need for this accessibility circumvention.
// These members were public in the Stride.Games.Fork package; stock Stride keeps them internal.

public static class GameContextX
{
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "RequestedWidth")]
    public static extern ref int RequestedWidth(this GameContext @this);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "RequestedHeight")]
    public static extern ref int RequestedHeight(this GameContext @this);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "RequestedBackBufferFormat")]
    public static extern ref PixelFormat RequestedBackBufferFormat(this GameContext @this);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "RequestedDepthStencilFormat")]
    public static extern ref PixelFormat RequestedDepthStencilFormat(this GameContext @this);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "RequestedGraphicsProfile")]
    public static extern ref GraphicsProfile[] RequestedGraphicsProfile(this GameContext @this);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_RunCallback")]
    public static extern void SetRunCallback(this GameContext @this, Action value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_ExitCallback")]
    public static extern void SetExitCallback(this GameContext @this, Action value);
}

public static class GameTimeX
{
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "Update")]
    public static extern void Update(this GameTime @this, TimeSpan totalGameTime, TimeSpan elapsedGameTime, bool incrementFrameCount);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "Reset")]
    public static extern void Reset(this GameTime @this, TimeSpan totalGameTime);
}
