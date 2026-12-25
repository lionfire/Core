using LionFire.ExtensionMethods.Collections;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Batch_;

public class _Batch
{
    static string Text<T>(IEnumerable<IEnumerable<T>> batches) => string.Join(" | ", batches.Select(b => string.Join(" ", b)));

    [Fact]
    public void KeepsTheOrder_AndTheLastBatchHasTheRest()
    {
        Assert.Equal("1 2 3 | 4 5 6 | 7", Text(Enumerable.Range(1, 7).Batch(3)));
        Assert.Equal("1 2 | 3 4", Text(Enumerable.Range(1, 4).Batch(2)));
        Assert.Equal("a", Text(new[] { "a" }.Batch(3)));
        Assert.Empty(Array.Empty<int>().Batch(3));
    }

    [Fact]
    public void ReadsNothingBeforeItIsAsked()
    {
        var read = 0;
        var batches = Enumerable.Range(1, 4).Select(i => { read++; return i; }).Batch(2);
        Assert.Equal(0, read);
        Assert.Equal("1 2 | 3 4", Text(batches));
    }

    [Fact]
    public void ABatchCanBeReadAgain()
    {
        var first = Enumerable.Range(1, 4).Batch(2).First();
        Assert.Equal(new[] { 1, 2 }, first);
        Assert.Equal(new[] { 1, 2 }, first);
    }
}
