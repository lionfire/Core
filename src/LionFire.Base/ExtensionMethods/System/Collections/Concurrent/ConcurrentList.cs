using System;
using System.Collections;
using System.Collections.Generic;

namespace LionFire.Collections.Concurrent
{
    /// <summary>
    /// A list that several threads can use at once: each call is done as a whole, under one lock.
    /// Going through it gives the items that were in it at the start, so it may change meanwhile.
    /// </summary>
    /// <remarks>Two calls in a row aren't one: hold <see cref="SyncRoot"/> when the second depends on the first.</remarks>
    public class ConcurrentList<T> : IList, IList<T>
    {
        private readonly List<T> items = new();

        public object SyncRoot { get; } = new();

        public ConcurrentList() { }
        public ConcurrentList(IEnumerable<T> items) => this.items.AddRange(items);

        #region Reading

        public int Count { get { lock (SyncRoot) return items.Count; } }

        public bool Contains(T item) { lock (SyncRoot) return items.Contains(item); }
        public int IndexOf(T item) { lock (SyncRoot) return items.IndexOf(item); }

        /// <summary>Linq's ToArray asks for the count first, and fails when the list grows before it copies.</summary>
        public T[] ToArray() { lock (SyncRoot) return items.ToArray(); }

        public void CopyTo(T[] array, int arrayIndex) { lock (SyncRoot) items.CopyTo(array, arrayIndex); }

        public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)ToArray()).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        #endregion

        #region Changing

        public void Add(T item) { lock (SyncRoot) items.Add(item); }

        public void AddRange(IEnumerable<T> items)
        {
            var added = new List<T>(items); // Before the lock: this can run code of the caller
            lock (SyncRoot) this.items.AddRange(added);
        }

        public void Insert(int index, T item) { lock (SyncRoot) items.Insert(index, item); }
        public bool Remove(T item) { lock (SyncRoot) return items.Remove(item); }
        public void RemoveAt(int index) { lock (SyncRoot) items.RemoveAt(index); }
        public void Clear() { lock (SyncRoot) items.Clear(); }

        T IList<T>.this[int index]
        {
            get { lock (SyncRoot) return items[index]; }
            set { lock (SyncRoot) items[index] = value; }
        }

        #endregion

        #region IList

        public bool IsReadOnly => false;
        public bool IsFixedSize => false;
        public bool IsSynchronized => true;

        object IList.this[int index]
        {
            get => ((IList<T>)this)[index];
            set => ((IList<T>)this)[index] = (T)value;
        }

        public int Add(object value) { lock (SyncRoot) return ((IList)items).Add(value); }
        public void Insert(int index, object value) { lock (SyncRoot) ((IList)items).Insert(index, value); }
        public void Remove(object value) { lock (SyncRoot) ((IList)items).Remove(value); }
        public bool Contains(object value) { lock (SyncRoot) return ((IList)items).Contains(value); }
        public int IndexOf(object value) { lock (SyncRoot) return ((IList)items).IndexOf(value); }
        public void CopyTo(Array array, int index) { lock (SyncRoot) ((ICollection)items).CopyTo(array, index); }

        #endregion
    }
}
