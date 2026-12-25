using LionFire.Structures;
using System;
using System.Runtime.CompilerServices;
using Xunit;

namespace WeakReferenceX_;

public class _WeakReferenceX
{
    [Fact]
    public void GivesTheTargetWithItsType()
    {
        var target = new Version(1, 2);
        var reference = new WeakReferenceX<Version>(target);

        Version found = reference.Target;
        Assert.Same(target, found);
        Assert.True(reference.IsAlive);
        Assert.False(reference.TrackResurrection);
        Assert.True(new WeakReferenceX<Version>(target, true).TrackResurrection);
        GC.KeepAlive(target);
    }

    [Fact]
    public void TargetCanChange()
    {
        var (first, second) = (new Version(1, 0), new Version(2, 0));
        var reference = new WeakReferenceX<Version>(first) { Target = second };

        Assert.Same(second, reference.Target);
        Assert.Same(second, ((WeakReference)reference).Target); // Both views are of the same reference
        reference.Target = null;
        Assert.Null(reference.Target);
        Assert.False(reference.IsAlive);
        GC.KeepAlive(second);
    }

    [Fact]
    public void LetsTheTargetGo()
    {
        var reference = ToSomethingNobodyKeeps();
        for (var i = 0; i < 10 && reference.IsAlive; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
        Assert.Null(reference.Target);
        Assert.False(reference.IsAlive);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReferenceX<object> ToSomethingNobodyKeeps() => new(new object());
    }
}
