using LionFire.Assets;
using LionFire.Collections;
using Newtonsoft.Json;
using System.Collections.Generic;
using Xunit;

namespace AssetHandles_;

public class AssetHandleJsonTests
{
    public class Thing { }

    public class Holder
    {
        public RAsset<Thing> Read { get; set; }
        public RWAsset<Thing> ReadWrite { get; set; }
    }

    [Fact]
    public void P_ReadWriteHandle_KeepsPath()
        => Assert.Equal("FE`Engineer", JsonConvert.DeserializeObject<Holder>("""{"ReadWrite":{"Reference":{"Path":"FE`Engineer"}}}""").ReadWrite.AssetPath);

    [Fact]
    public void P_ReadHandle_KeepsPath()
        => Assert.Equal("Landmark", JsonConvert.DeserializeObject<Holder>("""{"Read":"Landmark"}""").Read.AssetPath);

    [Fact]
    public void P_ReadHandle_NullStaysNull()
        => Assert.Null(JsonConvert.DeserializeObject<Holder>("""{"Read":null}""").Read);
}

public class MultiBindableConcurrentDictionaryTests
{
    [Fact]
    public void P_WorksAsIDictionary()
    {
        var source = new MultiBindableConcurrentDictionary<int, string>();
        var added = 0;
        source.CollectionChanged += _ => added++;
        IDictionary<int, string> d = source;

        Assert.False(d.ContainsKey(1));
        d.Add(1, "a");
        d.Add(new KeyValuePair<int, string>(2, "b"));

        Assert.Equal(2, added);
        Assert.True(d.TryGetValue(1, out var a));
        Assert.Equal("a", a);
        Assert.Equal("b", ((IReadOnlyDictionary<int, string>)source)[2]);
        Assert.Equal(2, d.Count);
        Assert.True(d.Remove(1));
        Assert.Single(d);
    }
}
