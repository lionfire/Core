// Based on https://github.com/bhaeussermann/weak-dictionary (license: 3-clause BSD)
//  - Changed to ConcurrentDictionary
//  - added GetOrAdd, TryAdd
#define ConcurrentDictionary

using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace LionFire.Collections;

public class WeakDictionary<TKey, TValue> : IDictionary<TKey, TValue>
        where TValue : class
{
#if ConcurrentDictionary
    private IDictionary<TKey, WeakReference> internalDictionary => concurrentInternalDictionary;
    private readonly ConcurrentDictionary<TKey, WeakReference> concurrentInternalDictionary = new ConcurrentDictionary<TKey, WeakReference>();
#else
    private readonly IDictionary<TKey, WeakReference> internalDictionary = new Dictionary<TKey, WeakReference>();
#endif
    private readonly ConditionalWeakTable<TValue, Finalizer> conditionalWeakTable = new ConditionalWeakTable<TValue, Finalizer>();

    public TValue this[TKey key]
    {
        get => (TValue)this.internalDictionary[key].Target;
        set
        {
            Remove(key);
            Add(key, value);
        }
    }

    public ICollection<TKey> Keys => this.internalDictionary.Keys;

    public ICollection<TValue> Values => this.internalDictionary.Values.Select(r => (TValue)r.Target).ToArray();

    public int Count => this.internalDictionary.Count;

    public bool IsReadOnly => false;

    /// <remarks>
    /// An entry can outlive its value: the garbage collector clears the weak reference first, and the finalizer that removes
    /// the entry runs later. Such an entry counts as missing.
    /// </remarks>
    public TValue GetOrAdd(TKey key, Func<TKey, TValue> factory)
    {
        TValue newValue = null;
        while (true)
        {
            if (concurrentInternalDictionary.TryGetValue(key, out var existing) && existing.Target is TValue value) return value;

            newValue ??= factory(key);
            if (TrySet(key, newValue, existing)) return newValue;
        }
    }

    /// <summary>Stores a value unless another thread got there first.</summary>
    /// <param name="collected">The entry to replace, whose value is gone, or null if there was no entry.</param>
    private bool TrySet(TKey key, TValue value, WeakReference collected)
    {
        var weakReference = new WeakReference(value);
        if (collected == null ? !concurrentInternalDictionary.TryAdd(key, weakReference) : !concurrentInternalDictionary.TryUpdate(key, weakReference, collected)) return false;

        // Removes only its own entry: by the time it runs, the key may have a new value.
        var finalizer = new Finalizer(key);
        finalizer.ValueFinalized += k => ((ICollection<KeyValuePair<TKey, WeakReference>>)concurrentInternalDictionary).Remove(new(k, weakReference));
        conditionalWeakTable.Add(value, finalizer);
        return true;
    }

    public void Add(TKey key, TValue value)
    {
        if (!TryAdd(key, value)) throw new AlreadyException();
    }
    public bool TryAdd(TKey key, TValue value)
    {
        concurrentInternalDictionary.TryGetValue(key, out var existing);
        return existing?.Target == null && TrySet(key, value, existing);
    }

    public void Add(KeyValuePair<TKey, TValue> item) => Add(item.Key, item.Value);

    public void Clear() => this.internalDictionary.Clear();

    public bool Contains(KeyValuePair<TKey, TValue> item)
    {
        return this.internalDictionary.TryGetValue(item.Key, out var valueReference) && Equals(valueReference.Target, item.Value);
    }

    public bool ContainsKey(TKey key) => this.internalDictionary.ContainsKey(key);

    public void CopyTo(KeyValuePair<TKey, TValue>[] array, int arrayIndex)
    {
        foreach (KeyValuePair<TKey, WeakReference> keyValuePair in this.internalDictionary)
        {
            array[arrayIndex++] = new KeyValuePair<TKey, TValue>(keyValuePair.Key, (TValue)keyValuePair.Value.Target);
        }
    }

    public bool Remove(TKey key) => this.internalDictionary.Remove(key);

    public bool Remove(KeyValuePair<TKey, TValue> item)
    {
        return this.internalDictionary.TryGetValue(item.Key, out var valueReference)
            && Equals(valueReference.Target, item.Value)
            && this.internalDictionary.Remove(item.Key);
    }

    public bool TryGetValue(TKey key, out TValue value)
    {
        if (this.internalDictionary.TryGetValue(key, out var valueReference) && valueReference.Target is TValue target)
        {
            value = target;
            return true;
        }

        value = default;
        return false;
    }

    public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator()
    {
        return this.internalDictionary.Select(kvp => new KeyValuePair<TKey, TValue>(kvp.Key, (TValue)kvp.Value.Target)).GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private sealed class Finalizer
    {
        private readonly TKey valueKey;

        public Finalizer(TKey valueKey)
        {
            this.valueKey = valueKey;
        }

        ~Finalizer()
        {
            ValueFinalized?.Invoke(this.valueKey);
        }

        public event ValueFinalizedDelegate ValueFinalized;
    }

    private delegate void ValueFinalizedDelegate(TKey valueKey);
}
