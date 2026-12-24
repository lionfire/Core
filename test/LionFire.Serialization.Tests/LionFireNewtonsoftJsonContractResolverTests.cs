using LionFire.Serialization.Json.Newtonsoft;
using Newtonsoft.Json;
using System.Collections;
using System.Collections.Generic;
using Xunit;

namespace LionFire.Serialization.Tests;

public class LionFireNewtonsoftJsonContractResolverTests
{
    /// <summary>Like an instantiation: an object with its own data that also enumerates its children.</summary>
    [JsonObject]
    public class Node : IEnumerable<Node>
    {
        public string? Name { get; set; }
        public List<Node>? Children { get; set; }

        public IEnumerator<Node> GetEnumerator() => (Children ?? []).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    public class Holder
    {
        public Node? Node { get; set; }
        public List<int>? List { get; set; }

        public Node? Resolved { get; set; }
        public bool ShouldSerializeResolved() => false;
    }

    private static string Serialize(object o) => JsonConvert.SerializeObject(o, new JsonSerializerSettings
    {
        ContractResolver = new LionFireNewtonsoftJsonContractResolver(),
    });

    [Fact]
    public void EnumerableObjectWithoutItemsIsKept()
        => Assert.Equal("""{"Node":{"Name":"ground"}}""", Serialize(new Holder { Node = new Node { Name = "ground" } }));

    [Fact]
    public void EmptyAndNullCollectionsAreOmitted()
        => Assert.Equal("{}", Serialize(new Holder { List = [] }));

    [Fact]
    public void ShouldSerializeMethodIsHonoredOnCollections()
        => Assert.Equal("{}", Serialize(new Holder { Resolved = new Node { Children = [new Node { Name = "child" }] } }));
}
