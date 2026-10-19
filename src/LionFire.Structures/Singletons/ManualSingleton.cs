using System;
using System.Threading;

namespace LionFire.Structures;

public static class ManualSingletonConfig
{
    public static Func<Type, LazyThreadSafetyMode> GetLazyThreadSafetyMode = t => LazyThreadSafetyMode.ExecutionAndPublication;
}

/// <summary>
/// A process-wide instance of <typeparamref name="T"/>: set once (or back to null), or created on first use.
/// </summary>
/// <remarks>
/// Thread-safe. The instance is published with a compare-and-swap, so threads that set or create it at the same time agree
/// on one instance: setting the instance that is already set is a no-op, and the first-use getters
/// (<see cref="GuaranteedInstance"/>, <see cref="GetGuaranteedInstance{CreateType}()"/>, <see cref="SetIfMissing"/>) return
/// whichever instance won. Setting a different non-null instance while one is set still throws.
/// <para>
/// The setter used to read the field twice (equal? then already set?), so two threads setting the same instance could
/// both see null at the first read and one of them see the other's write at the second, and throw "Instance can only be set
/// once or back to null." That failed about one parallel optimization in 40: its batches start together and each calls
/// <c>Log.Get</c>, which sets <c>ManualSingleton&lt;ILoggerFactory&gt;</c> on first use (2026-10-18).
/// </para>
/// </remarks>
public sealed class ManualSingleton<T>
where T : class
{
    static ManualSingleton()
    {
        ManualSingletonRegistrar.List.Add(typeof(T));
    }

    #region Instance

    public static T Instance
    {
        get => Volatile.Read(ref instance);
        set
        {
            if (value == null)
            {
                if (Interlocked.Exchange(ref instance, null) != null) ManualSingleton.RaiseInstanceChanged<T>(null);
                return;
            }
            if (!TryPublish(value, out _)) throw new NotSupportedException("Instance can only be set once or back to null.");
        }
    }
    private static T instance;

    /// <summary>
    /// Sets <paramref name="value"/> as the instance unless one is set. True when <paramref name="value"/> is now the
    /// instance (set by this call or already), false when a different instance is; <paramref name="current"/> is the instance.
    /// </summary>
    private static bool TryPublish(T value, out T current)
    {
        var previous = Interlocked.CompareExchange(ref instance, value, null);
        if (previous == null)
        {
            current = value;
            ManualSingleton.RaiseInstanceChanged<T>(value);
            return true;
        }
        current = previous;
        return ReferenceEquals(previous, value);
    }

    /// <summary>The instance, else <paramref name="created"/> published as it (when not null).</summary>
    private static T GetOrPublish(T created)
    {
        if (created == null) return Volatile.Read(ref instance);
        TryPublish(created, out var current);
        return current;
    }

    #endregion

    // See  http://csharpindepth.com/Articles/General/Singleton.aspx implementation #6

    public static T GuaranteedInstance
    {
        get
        {
            var current = Volatile.Read(ref instance);
            return current ?? GetOrPublish(lazyGuaranteedInstance.Value);
        }
    }
    private static readonly Lazy<T> lazyGuaranteedInstance = new Lazy<T>(() => (T)ManualSingletonProvider.GuaranteedInstanceProvider(typeof(T)), ManualSingletonConfig.GetLazyThreadSafetyMode(typeof(T)));

    /// <param name="obj"></param>
    /// <returns>True if object was missing, and was set to obj.  False otherwise.</returns>
    public static bool SetIfMissing(T obj)
    {
        if (obj == null) return Volatile.Read(ref instance) == null;
        if (Interlocked.CompareExchange(ref instance, obj, null) != null) return false;
        ManualSingleton.RaiseInstanceChanged<T>(obj);
        return true;
    }

    /// <summary>
    /// The instance, else a new <typeparamref name="CreateType"/> set as it. Threads that race to create it may each
    /// construct one; all of them get the one that was set.
    /// </summary>
    public static T GetGuaranteedInstance<CreateType>()
        where CreateType : class, T, new()
        => Volatile.Read(ref instance) ?? GetOrPublish(new CreateType());

    /// <summary>
    /// The instance, else the result of <paramref name="createFunc"/> set as it. Threads that race to create it may each call
    /// <paramref name="createFunc"/>; all of them get the one that was set.
    /// </summary>
    public static T GetGuaranteedInstance<CreateType>(Func<CreateType> createFunc)
        where CreateType : T
        => Volatile.Read(ref instance) ?? GetOrPublish(createFunc());

    /// <inheritdoc cref="GetGuaranteedInstance{CreateType}(Func{CreateType})"/>
    public static T GetGuaranteedInstance(Func<object> createFunc)
        => Volatile.Read(ref instance) ?? GetOrPublish((T)createFunc()); // CAST

}
public sealed class ManualSingleton
{
    public static object GetInstance(object obj, Type type) => typeof(ManualSingleton<>).MakeGenericType(type).GetProperty("Instance").GetValue(null);
    public static void SetInstance(object obj, Type type) => typeof(ManualSingleton<>).MakeGenericType(type).GetProperty("Instance").SetValue(null, obj);

    public static void RaiseInstanceChanged<T>(T instance)
    {
        InstanceChanged?.Invoke(typeof(T), instance);
    }

    public static event Action<Type, object> InstanceChanged;
}
