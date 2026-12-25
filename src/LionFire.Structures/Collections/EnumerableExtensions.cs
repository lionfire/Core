using System.Collections.Generic;
using System.Linq;

namespace LionFire.ExtensionMethods.Collections;

public static class EnumerableExtensions
{
    /// <summary>.NET's own <see cref="Enumerable.Chunk"/>, under the name that callers know.</summary>
    public static IEnumerable<IEnumerable<T>> Batch<T>(this IEnumerable<T> items, int maxItems) => items.Chunk(maxItems);
}
