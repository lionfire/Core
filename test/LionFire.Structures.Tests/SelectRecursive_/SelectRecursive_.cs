using LionFire;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace SelectRecursive_;

public class _SelectRecursive
{
    private record Node(string Name, params Node[] Children);

    private static readonly Node[] Trees =
    [
        new("a", new Node("a1", new Node("a1x"), new Node("a1y")), new Node("a2")),
        new("b"),
        new("c", new Node("c1")),
    ];

    [Fact]
    public void ParentsComeBeforeTheirChildren()
        => Assert.Equal(["a", "a1", "a1x", "a1y", "a2", "b", "c", "c1"], Trees.SelectRecursive(n => n.Children).Select(r => r.Item.Name));

    [Fact]
    public void DepthCountsFromZero()
        => Assert.Equal([0, 1, 2, 2, 1, 0, 0, 1], Trees.SelectRecursive(n => n.Children).Select(r => r.Depth));

    [Fact]
    public void ARefusedItemTakesItsDescendantsAlong()
    {
        Assert.Equal(["a", "a2", "b", "c", "c1"], Trees.SelectRecursive(n => n.Children, r => r.Item.Name != "a1").Select(r => r.Item.Name));
        Assert.Equal(["a", "a1", "a2", "b", "c", "c1"], Trees.SelectRecursive(n => n.Children, r => r.Depth < 2).Select(r => r.Item.Name));
    }

    [Fact]
    public void NoConditionTakesEverything()
        => Assert.Equal(8, Trees.SelectRecursive(n => n.Children, null).Count());

    [Fact]
    public void NothingGivesNothing()
        => Assert.Empty(Array.Empty<Node>().SelectRecursive(n => n.Children));

    [Fact]
    public void LooksNoFurtherThanAsked()
    {
        var asked = new List<string>();
        var found = Trees.SelectRecursive(n => { asked.Add(n.Name); return n.Children; });
        Assert.Empty(asked);

        Assert.Equal("a1", found.Skip(1).First().Item.Name);
        Assert.Equal(["a"], asked);
    }

    [Fact]
    public void CanBeReadTwice()
    {
        var found = Trees.SelectRecursive(n => n.Children);
        Assert.Equal(found.Select(r => r.Item.Name).ToList(), found.Select(r => r.Item.Name).ToList());
    }

    /// <summary>These two overloads are older and go one level down only.</summary>
    [Fact]
    public void WithoutASelectorItGoesOneLevelDown()
    {
        Assert.Equal(new object[] { "x" }, new object[] { "x" }.SelectRecursive());
        object[] inner = [1, 2];
        Assert.Equal(new object[] { inner, 1, 2, 3 }, new object[] { inner, 3 }.SelectRecursive());
    }
}
