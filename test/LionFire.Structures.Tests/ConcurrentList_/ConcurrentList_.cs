using LionFire.Collections.Concurrent;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace ConcurrentList_;

public class _ConcurrentList
{
    [Fact]
    public void KeepsItemsInTheOrderAdded()
    {
        var list = new ConcurrentList<int> { 3, 1, 2 };
        list.AddRange([5, 4]);

        Assert.Equal([3, 1, 2, 5, 4], list);
        Assert.Equal(5, list.Count);
        Assert.Equal([7, 7, 8], new ConcurrentList<int>([7, 7, 8]));
        Assert.Empty(new ConcurrentList<int>());
    }

    [Fact]
    public void ChangesLikeAList()
    {
        var list = new ConcurrentList<string>(["a", "b", "c", "b"]);

        list.Insert(1, "x");
        Assert.True(list.Remove("b")); // The first one only
        Assert.False(list.Remove("not there"));
        list.RemoveAt(0);
        Assert.Equal(["x", "c", "b"], list);

        IList<string> byIndex = list;
        byIndex[1] = "d";
        Assert.Equal("d", byIndex[1]);
        Assert.Equal(1, list.IndexOf("d"));
        Assert.Equal(-1, list.IndexOf("c"));
        Assert.True(list.Contains("b"));
        Assert.False(list.Contains("c"));

        list.Clear();
        Assert.Empty(list);
        Assert.Equal(0, list.Count);
    }

    [Fact]
    public void ReportsWhatItIs()
    {
        var list = new ConcurrentList<int>();
        Assert.False(list.IsReadOnly);
        Assert.False(list.IsFixedSize);
        Assert.True(list.IsSynchronized);
        Assert.NotNull(list.SyncRoot);
        Assert.Same(list.SyncRoot, list.SyncRoot);
    }

    [Fact]
    public void RefusesIndexesOutsideTheList()
    {
        var list = new ConcurrentList<int>([1, 2]);
        Assert.Throws<ArgumentOutOfRangeException>(() => list.RemoveAt(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => list.Insert(3, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ((IList<int>)list)[2]);
        Assert.Throws<ArgumentOutOfRangeException>(() => ((IList<int>)list)[-1] = 0);
        Assert.Equal([1, 2], list);
    }

    [Fact]
    public void WorksAsAnUntypedList()
    {
        var list = new ConcurrentList<string>(["a"]);
        IList untyped = list;

        Assert.Equal(1, untyped.Add("b"));
        untyped.Insert(0, "c");
        Assert.Equal(2, untyped.IndexOf("b"));
        Assert.True(untyped.Contains("a"));
        untyped.Remove("a");
        Assert.Equal(["c", "b"], list);
        Assert.Equal(["c", "b"], untyped.Cast<string>());
    }

    [Fact]
    public void CopiesToArrays()
    {
        var list = new ConcurrentList<int>([1, 2]);

        var typed = new int[4];
        list.CopyTo(typed, 1);
        Assert.Equal([0, 1, 2, 0], typed);

        Array untyped = new int[3];
        list.CopyTo(untyped, 1);
        Assert.Equal(new[] { 0, 1, 2 }, untyped);
    }

    [Fact]
    public void ReadsAndWritesByIndexAsAnUntypedList()
    {
        IList untyped = new ConcurrentList<string>(["a", "b"]);
        untyped[1] = "c";
        Assert.Equal("c", untyped[1]);
    }

    [Fact]
    public void AddSaysWhereTheItemWent_EvenWhenItIsThereTwice()
    {
        IList untyped = new ConcurrentList<string>(["a", "b"]);
        Assert.Equal(2, untyped.Add("a"));
    }

    [Fact]
    public void CanChangeWhileSomethingGoesThroughIt()
    {
        var list = new ConcurrentList<int>([1, 2, 3]);
        var seen = new List<int>();
        foreach (var item in list)
        {
            seen.Add(item);
            list.Remove(item);
        }
        Assert.Equal([1, 2, 3], seen); // What was in it at the start
        Assert.Empty(list);
    }

    [Fact]
    public async Task LosesNothingWhenManyThreadsAdd()
    {
        const int threads = 8, each = 2000;
        var list = new ConcurrentList<int>();
        using var start = new ManualResetEventSlim();

        await Task.WhenAll(Enumerable.Range(0, threads).Select(t => Task.Factory.StartNew(() =>
        {
            start.Wait();
            for (var i = 0; i < each; i++) list.Add(t * each + i);
        }, TaskCreationOptions.LongRunning)).Append(Task.Run(start.Set)));

        Assert.Equal(threads * each, list.Count);
        Assert.Equal(Enumerable.Range(0, threads * each), list.Order());
    }

    [Fact]
    public async Task StaysWholeWhileThreadsAddRemoveAndRead()
    {
        var list = new ConcurrentList<int>();
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        await Task.WhenAll(Enumerable.Range(1, 6).Select(t => Task.Factory.StartNew(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                list.Add(t);
                Assert.True(list.Contains(t));
                Assert.InRange(list.ToArray().Length, 1, 6); // Each thread has one item in it at most
                Assert.InRange(list.Count(), 1, 6);
                Assert.True(list.Remove(t));
            }
        }, TaskCreationOptions.LongRunning)));

        Assert.Empty(list);
    }
}
