#nullable enable
using LionFire.Instantiating;
using LionFire.Persistence.Handles;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Instantiating_;

/// <summary>Templates that have others in them, which have others in turn</summary>
public class TemplateChildrenTests
{
    public class TBox : IHierarchicalTemplate, ITemplate<Box>
    {
        public string? Name { get; set; }
        public InstantiationCollection Children { get; } = [];
        IInstantiationCollection IHierarchicalTemplate.Children => Children;
        public override string ToString() => Name ?? "";
    }
    public class Box : IHierarchicalTemplateInstance
    {
        public TBox? Template { get; set; }
        public List<object> Boxes { get; } = [];
        public void Add(object child) => Boxes.Add(child);
        public void Add(IEnumerable<object> children) => Boxes.AddRange(children);
        public int Count => 1 + Boxes.OfType<Box>().Sum(b => b.Count);
    }

    private static Instantiation<TBox> Of(TBox template, string key, params Instantiation<TBox>[] children)
    {
        var result = new Instantiation<TBox> { Template = template, Key = key };
        foreach (var child in children) result.Children.Add((IInstantiation)child);
        return result;
    }

    [Fact]
    public void ATemplateThatContainsItselfIsRefused()
    {
        var (a, b) = (new TBox { Name = "A" }, new TBox { Name = "B" });
        a.Children.Add((IInstantiation)Of(b, "b"));
        Assert.Equal(2, a.Create<Box>().Count);

        b.Children.Add((IInstantiation)Of(a, "a"));
        Assert.Contains("contains itself", Assert.Throws<InvalidOperationException>(() => a.Create<Box>()).Message);
        Assert.Throws<InvalidOperationException>(() => a.Create<Box>()); // It isn't taken for one of those that are being made
    }

    [Fact]
    public void OneTemplateCanBeInMoreThanOnePlace()
    {
        var (part, box) = (new TBox { Name = "Part" }, new TBox { Name = "Box" });
        box.Children.Add((IInstantiation)Of(part, "1"));
        box.Children.Add((IInstantiation)Of(part, "2", Of(part, "3", Of(box, "4"))));
        // An instantiation has others of the same template in it, and that has an end
        Assert.Throws<InvalidOperationException>(() => box.Create<Box>());

        var outer = new TBox { Name = "Outer" };
        outer.Children.Add((IInstantiation)Of(part, "1", Of(part, "2", Of(part, "3"))));
        Assert.Equal(4, outer.Create<Box>().Count);
        Assert.Equal(5, ((Box)Of(part, "1", Of(outer, "2")).Create()).Count);
    }

    /// <summary>A handle to it is what everybody has who names it.</summary>
    [Fact]
    public void JsonDoesNotChangeTheTemplateOfAHandle()
    {
        var loaded = new TBox { Name = "Loaded" };
        var instantiation = new Instantiation<TBox> { RTemplate = new ObjectHandle<TBox>(loaded) };

        Assert.ThrowsAny<Exception>(() => JsonConvert.PopulateObject("""{"Template":{"Name":"Changed"}}""", instantiation));
        Assert.Equal("Loaded", loaded.Name);

        var own = JsonConvert.DeserializeObject<Instantiation<TBox>>("""{"Template":{"Name":"Own"}}""")!;
        Assert.Equal("Own", own.Template.Name);
    }
}
