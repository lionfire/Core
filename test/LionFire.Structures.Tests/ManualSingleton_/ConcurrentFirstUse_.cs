using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using LionFire.Dependencies;
using LionFire.Structures;
using Xunit;

namespace ManualSingleton_;

/// <summary>
/// <see cref="ManualSingleton{T}"/> under concurrent first use. Parallel optimizations failed about one run in 40 with
/// "Instance can only be set once or back to null." (2026-10-18): their batches start together and each calls
/// <c>Log.Get</c>, which sets <c>ManualSingleton&lt;ILoggerFactory&gt;</c> through <see cref="ServiceLocator"/> on first use.
/// The setter read the field twice (equal? then already set?), so a thread setting the same instance could see null at the
/// first read and the other thread's write at the second, and throw.
/// </summary>
/// <remarks>Each test has its own marker types: the singletons are process-wide.</remarks>
public class ConcurrentFirstUse_
{
    private const int Threads = 4;
    private const int Iterations = 20_000; // the old setter threw in ~1% of these rounds (4 threads), so a round set always hits it

    /// <summary>
    /// Runs <paramref name="iterations"/> rounds: <paramref name="reset"/>, then <paramref name="threads"/> threads released
    /// together each run <paramref name="act"/>. Returns what they threw.
    /// </summary>
    private static List<Exception> Race(Action reset, Action<int> act, int threads = Threads, int iterations = Iterations)
    {
        var errors = new ConcurrentQueue<Exception>();
        using var barrier = new Barrier(threads + 1);
        var stop = false;
        var workers = Enumerable.Range(0, threads).Select(index => new Thread(() =>
        {
            while (true)
            {
                barrier.SignalAndWait();
                if (Volatile.Read(ref stop)) return;
                try { act(index); }
                catch (Exception ex) { errors.Enqueue(ex); }
                barrier.SignalAndWait();
            }
        }) { IsBackground = true }).ToList();
        workers.ForEach(t => t.Start());
        for (int i = 0; i < iterations && errors.IsEmpty; i++)
        {
            reset();
            barrier.SignalAndWait(); // go
            barrier.SignalAndWait(); // all done
        }
        Volatile.Write(ref stop, true);
        barrier.SignalAndWait();
        workers.ForEach(t => t.Join());
        return errors.ToList();
    }

    private sealed class SameInstanceMarker { }

    [Fact]
    public void Threads_setting_the_same_instance_never_throw_and_it_is_published_once()
    {
        var value = new SameInstanceMarker();
        int published = 0;
        void OnChanged(Type type, object instance) { if (type == typeof(SameInstanceMarker) && instance != null) Interlocked.Increment(ref published); }
        ManualSingleton.InstanceChanged += OnChanged;
        try
        {
            int rounds = 0;
            var errors = Race(() => { ManualSingleton<SameInstanceMarker>.Instance = null; rounds++; },
                _ => ManualSingleton<SameInstanceMarker>.Instance = value);

            Assert.Empty(errors);
            Assert.Same(value, ManualSingleton<SameInstanceMarker>.Instance);
            Assert.Equal(rounds, published); // one change per round, however many threads set it
        }
        finally
        {
            ManualSingleton.InstanceChanged -= OnChanged;
            ManualSingleton<SameInstanceMarker>.Instance = null;
        }
    }

    private sealed class GuaranteedMarker { }

    [Fact]
    public void Threads_reading_GuaranteedInstance_on_first_use_all_get_the_one_instance()
    {
        var seen = new GuaranteedMarker[Threads];
        var errors = Race(() => { ManualSingleton<GuaranteedMarker>.Instance = null; Array.Clear(seen); },
            i =>
            {
                seen[i] = ManualSingleton<GuaranteedMarker>.GuaranteedInstance;
                if (!ReferenceEquals(seen[i], ManualSingleton<GuaranteedMarker>.Instance)) throw new InvalidOperationException("Got an instance that is not the singleton.");
            });

        Assert.Empty(errors);
        Assert.All(seen, s => Assert.Same(ManualSingleton<GuaranteedMarker>.Instance, s));
        ManualSingleton<GuaranteedMarker>.Instance = null;
    }

    private interface IBroker { }
    private sealed class Broker : IBroker { }

    /// <summary>As <c>MBus.DefaultBroker</c>: each racing thread constructs its own instance; all must get the one that was set.</summary>
    [Fact]
    public void Threads_creating_with_GetGuaranteedInstance_all_get_the_instance_that_was_set()
    {
        var seen = new IBroker[Threads];
        var errors = Race(() => { ManualSingleton<IBroker>.Instance = null; Array.Clear(seen); },
            i => seen[i] = ManualSingleton<IBroker>.GetGuaranteedInstance<Broker>(), iterations: 2_000);

        Assert.Empty(errors);
        Assert.NotNull(ManualSingleton<IBroker>.Instance);
        Assert.All(seen, s => Assert.Same(ManualSingleton<IBroker>.Instance, s));
        ManualSingleton<IBroker>.Instance = null;
    }

    private interface ILoggerFactoryLike { }
    private sealed class LoggerFactoryLike : ILoggerFactoryLike { }
    private static readonly LoggerFactoryLike StableFactoryResult = new();

    /// <summary>
    /// <c>Log.Get</c>'s path: <c>ServiceLocator.TryGet&lt;ILoggerFactory&gt;(() =&gt; NullLoggerFactory.Instance, tryCreateIfMissing: true)</c>,
    /// a factory that returns the same instance every time (a marker interface here, so nothing registered for the real one
    /// in this process interferes).
    /// </summary>
    [Fact]
    public void ServiceLocator_TryGet_with_a_factory_on_first_use_never_throws()
    {
        var seen = new ILoggerFactoryLike[Threads];
        var errors = Race(() => { ManualSingleton<ILoggerFactoryLike>.Instance = null; Array.Clear(seen); },
            i => seen[i] = ServiceLocator.TryGet<ILoggerFactoryLike>(() => StableFactoryResult, tryCreateIfMissing: true));

        Assert.Empty(errors);
        Assert.All(seen, s => Assert.Same(StableFactoryResult, s));
        ManualSingleton<ILoggerFactoryLike>.Instance = null;
    }

    private interface IActivated { }
    private sealed class Activated : IActivated { }

    /// <summary>Without a factory, each racing thread activates its own instance; all must get the one that was set.</summary>
    [Fact]
    public void ServiceLocator_TryGet_activating_on_first_use_returns_the_one_instance_that_was_set()
    {
        var seen = new IActivated[Threads];
        var errors = Race(() => { ManualSingleton<IActivated>.Instance = null; Array.Clear(seen); },
            i => seen[i] = ServiceLocator.TryGet<IActivated, Activated>(tryCreateIfMissing: true), iterations: 2_000);

        Assert.Empty(errors);
        Assert.NotNull(ManualSingleton<IActivated>.Instance);
        Assert.All(seen, s => Assert.Same(ManualSingleton<IActivated>.Instance, s));
        ManualSingleton<IActivated>.Instance = null;
    }

    #region The semantics kept

    private sealed class SemanticsMarker { }

    [Fact]
    public void Setting_a_different_instance_while_one_is_set_still_throws_and_null_clears_it()
    {
        var first = new SemanticsMarker();
        var changes = new List<object>();
        void OnChanged(Type type, object instance) { if (type == typeof(SemanticsMarker)) changes.Add(instance); }
        ManualSingleton.InstanceChanged += OnChanged;
        try
        {
            ManualSingleton<SemanticsMarker>.Instance = first;
            ManualSingleton<SemanticsMarker>.Instance = first; // the same instance again: no-op, no change raised
            Assert.Throws<NotSupportedException>(() => ManualSingleton<SemanticsMarker>.Instance = new SemanticsMarker());
            Assert.Same(first, ManualSingleton<SemanticsMarker>.Instance);

            ManualSingleton<SemanticsMarker>.Instance = null;
            ManualSingleton<SemanticsMarker>.Instance = null; // already null: no change raised
            Assert.Null(ManualSingleton<SemanticsMarker>.Instance);

            var second = new SemanticsMarker();
            ManualSingleton<SemanticsMarker>.Instance = second; // back to null, then set again
            Assert.Same(second, ManualSingleton<SemanticsMarker>.Instance);
            Assert.Equal(new object[] { first, null, second }, changes);
        }
        finally
        {
            ManualSingleton.InstanceChanged -= OnChanged;
            ManualSingleton<SemanticsMarker>.Instance = null;
        }
    }

    private sealed class SetIfMissingMarker { }

    [Fact]
    public void SetIfMissing_sets_only_a_missing_instance_and_GetGuaranteedInstance_keeps_a_set_one()
    {
        try
        {
            var first = new SetIfMissingMarker();
            Assert.True(ManualSingleton<SetIfMissingMarker>.SetIfMissing(first));
            Assert.False(ManualSingleton<SetIfMissingMarker>.SetIfMissing(new SetIfMissingMarker()));
            Assert.False(ManualSingleton<SetIfMissingMarker>.SetIfMissing(first));
            Assert.Same(first, ManualSingleton<SetIfMissingMarker>.Instance);
            Assert.Same(first, ManualSingleton<SetIfMissingMarker>.GetGuaranteedInstance<SetIfMissingMarker>());
            Assert.Same(first, ManualSingleton<SetIfMissingMarker>.GetGuaranteedInstance(() => new SetIfMissingMarker()));
            Assert.Same(first, ManualSingleton<SetIfMissingMarker>.GuaranteedInstance);
        }
        finally { ManualSingleton<SetIfMissingMarker>.Instance = null; }
    }

    #endregion
}
