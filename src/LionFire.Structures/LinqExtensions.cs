using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace LionFire
{
    /// <summary>
    /// Extension methods for <see cref="T:System.Collections.Generic.IEnumerable`1"/> 
    /// </summary>
    public static class IEnumerableExtensions
    {
        public static IEnumerable<T> Append<T>(this IEnumerable<T> enumerable, T item) => enumerable.Concat(new T[] { item });

        // See SelectRecursive in Linq 

        // FIXME - actually recurse using SelectRecursive
        public static IEnumerable SelectRecursive(this IEnumerable source)
        {
            foreach (var directChild in source)
            {
                yield return directChild;
                if (directChild is IEnumerable enumerableChild)
                {
                    foreach (var descendant in enumerableChild)
                    {
                        yield return descendant;
                    }
                }
            }
        }

        // FIXME - actually recurse using SelectRecursive
        public static IEnumerable<T> SelectRecursive<T>(this IEnumerable<T> source)
        {
            foreach (T directChild in source)
            {
                yield return directChild;
                if (directChild is IEnumerable<T> enumerableChild)
                {
                    foreach (T descendant in enumerableChild)
                    {
                        yield return descendant;
                    }
                }
            }
        }

        // REVIEW - SelectMany



        //public static IEnumerable<T> SelectRecursive<T>(this T source, bool yieldTopItem = true)
        //    where T : IEnumerable<T>
        //{
        //    if (yieldTopItem) { yield return source; }
        //    foreach (T directChild in source)
        //    {
        //        foreach (var recurseChild in directChild.SelectRecursive())
        //        {
        //            yield return recurseChild;
        //        }
        //    }
        //}

        //public static IEnumerable<T> SelectRecursive<T>(this T source, Func<T, IEnumerable<T>> getChildren, bool yieldTopItem = true)
        //{
        //    if (yieldTopItem) { yield return source; }
        //    foreach (T directChild in getChildren(source))
        //    {
        //        foreach (var recurseChild in directChild.SelectRecursive(getChildren))
        //        {
        //            yield return recurseChild;
        //        }
        //    }
        //}

        #region SelectRecursive

        /// <summary>
        /// The items, and what is below them at any depth: each before what is below it.
        /// </summary>
        /// <param name="selector">What is directly below an item. Null is the same as nothing.</param>
        public static IEnumerable<IRecursion<T>> SelectRecursive<T>(this IEnumerable<T> source, Func<T, IEnumerable<T>> selector) => source.SelectRecursive(selector, null);

        /// <param name="predicate">Items that this refuses are left out, with all that is below them. Null refuses none.</param>
        /// <inheritdoc cref="SelectRecursive{T}(IEnumerable{T}, Func{T, IEnumerable{T}})"/>
        public static IEnumerable<IRecursion<T>> SelectRecursive<T>(this IEnumerable<T> source, Func<T, IEnumerable<T>> selector, Func<IRecursion<T>, bool> predicate)
        {
            var levels = new Stack<IEnumerator<T>>(); // Where we are on each level, down to the current one
            levels.Push(source.GetEnumerator());
            try
            {
                while (levels.Count > 0)
                {
                    var level = levels.Peek();
                    if (!level.MoveNext())
                    {
                        levels.Pop().Dispose();
                        continue;
                    }

                    var found = new Found<T>(levels.Count - 1, level.Current);
                    if (predicate != null && !predicate(found)) continue;
                    yield return found;

                    var below = selector(found.Item);
                    if (below != null) levels.Push(below.GetEnumerator());
                }
            }
            finally
            {
                foreach (var level in levels) level.Dispose();
            }
        }

        private sealed record Found<T>(int Depth, T Item) : IRecursion<T>;

        #endregion
    }

    /// <summary>An item that SelectRecursive found.</summary>
    public interface IRecursion<T>
    {
        /// <summary>0 for the items it started from</summary>
        int Depth { get; }
        T Item { get; }
    }
}
