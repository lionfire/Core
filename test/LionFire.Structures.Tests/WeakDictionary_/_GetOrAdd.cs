using LionFire.Collections;
using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Xunit;

namespace WeakDictionary_;

public class _GetOrAdd
{
    /// <summary>
    /// The garbage collector clears a value's weak reference before the finalizer that removes its entry has run.
    /// A caller must never see that in-between state as null.
    /// </summary>
    [Fact]
    public void P_NeverNullWhileValuesAreCollected()
    {
        var dictionary = new WeakDictionary<int, object>();
        const int keys = 2000;

        for (int round = 0; round < 50; round++)
        {
            AddAll(dictionary, keys);
            GC.Collect(); // Not waiting for finalizers: that window is what's tested
            for (int key = 0; key < keys; key++) Assert.NotNull(dictionary.GetOrAdd(key, _ => new object()));
        }
    }

    [Fact]
    public void P_FinalizerOfOldValueLeavesNewOneAlone()
    {
        var dictionary = new WeakDictionary<int, object>();
        const int keys = 2000;

        for (int round = 0; round < 50; round++)
        {
            AddAll(dictionary, keys);
            GC.Collect();
            var kept = Enumerable.Range(0, keys).Select(key => dictionary.GetOrAdd(key, _ => new object())).ToArray();
            GC.WaitForPendingFinalizers();
            for (int key = 0; key < keys; key++) Assert.Same(kept[key], dictionary.GetOrAdd(key, _ => new object()));
        }
    }

    [Fact]
    public void P_SharesLiveValue()
    {
        var dictionary = new WeakDictionary<int, object>();
        var value = dictionary.GetOrAdd(1, _ => new object());
        GC.Collect();
        GC.WaitForPendingFinalizers();
        Assert.Same(value, dictionary.GetOrAdd(1, _ => new object()));
        Assert.True(dictionary.TryGetValue(1, out var found));
        Assert.Same(value, found);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AddAll(WeakDictionary<int, object> dictionary, int keys)
    {
        for (int key = 0; key < keys; key++) dictionary.GetOrAdd(key, _ => new object());
    }
}
