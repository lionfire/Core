#nullable enable
using LionFire.Serialization.Json.Newtonsoft;
using Newtonsoft.Json;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using Xunit;

namespace ListedTypes_;

public class ListedTypesTests
{
    #region What files have

    public interface IPart { }
    public class Ship : IPart
    {
        public string? Name { get; set; }
        public IPart? Part { get; set; }
        public Engine? Engine { get; set; }
        public object? Extra { get; set; }
        public List<IPart>? Parts { get; set; }
        public Dictionary<string, object>? ByName { get; set; }
        public Type? Controller { get; set; }
        public Type[]? Controllers { get; set; }
        public Hostile? Hostile { get; set; }
        public Hostile[]? Hostiles { get; set; }
        public Box<Hostile>? HostileBox { get; set; }
        public Box<Engine>? Box { get; set; }
        public Action? Action { get; set; }
    }
    public class Station
    {
        public IPart Present { get; set; } = Hostile.Present;
        public IList PresentList { get; set; } = new ArrayList();
    }
    public class Engine : IPart { public int Power { get; set; } }
    public class Box<T> : IPart { public T? Content { get; set; } }
    public class Hostile : IPart
    {
        public static readonly Hostile Present = new();
        [ThreadStatic] public static int Touched;
        public Hostile() => Touched++;
        public string Command { get => ""; set => Touched++; }
    }
    public class HostileController { }

    #endregion

    private static ListedTypes Types() => new ListedTypes()
        .Add<Ship>("Ship")
        .Add<Station>("Station")
        .Add<Box<Engine>>("EngineBox")
        .Add<List<object>>("List")
        .AddParts(typeof(Engine), typeof(Box<>))
        .AddValue(typeof(Uri), "Pilot");

    private static JsonSerializerSettings Settings(ListedTypes? types = null)
    {
        var settings = new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.Auto, ContractResolver = new LionFireNewtonsoftJsonContractResolver(), NullValueHandling = NullValueHandling.Ignore };
        (types ?? Types()).ApplyTo(settings);
        return settings;
    }

    private static T Read<T>(string json) => JsonConvert.DeserializeObject<T>(json, Settings())!;

    [Fact]
    public void FilesHaveTheNamesOfTheList()
    {
        var ship = new Ship { Name = "One", Part = new Box<Engine> { Content = new() { Power = 3 } }, Engine = new() { Power = 4 }, Extra = new List<object> { new Ship { Name = "Two" } }, Controllers = [typeof(Uri)] };

        var json = JsonConvert.SerializeObject(ship, typeof(object), Settings());
        Assert.Contains("""{"$type":"Ship","Name":"One","Part":{"$type":"EngineBox","Content":{"Power":3}}""", json);
        Assert.Contains("""{"$type":"List","$values":[{"$type":"Ship","Name":"Two"}]}""", json);
        Assert.Contains("""["Pilot"]""", json);

        var loaded = Read<Ship>("""{"$type":"Ship","Name":"One","Part":{"$type":"EngineBox","Content":{"Power":3}},"Engine":{"Power":4},"Extra":{"$type":"List","$values":[{"$type":"Ship","Name":"Two"}]},"Controllers":["Pilot"],"Controller":"Pilot"}""");
        Assert.Equal(3, Assert.IsType<Box<Engine>>(loaded.Part).Content!.Power);
        Assert.Equal(4, loaded.Engine!.Power);
        Assert.Equal("Two", Assert.IsType<Ship>(Assert.Single(Assert.IsType<List<object>>(loaded.Extra))).Name);
        Assert.Equal([typeof(Uri)], loaded.Controllers);
        Assert.Equal(typeof(Uri), loaded.Controller);
    }

    /// <summary>Files from before the list</summary>
    [Fact]
    public void TheNamesThatDotNetHasStillCountForTypesInTheList()
    {
        foreach (var format in new[] { TypeNameAssemblyFormatHandling.Simple, TypeNameAssemblyFormatHandling.Full })
        {
            var json = JsonConvert.SerializeObject(new Box<Engine> { Content = new() { Power = 3 } }, typeof(object), new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.Auto, TypeNameAssemblyFormatHandling = format });
            Assert.Contains("Box`1[[", json);
            Assert.Equal(3, Assert.IsType<Box<Engine>>(Read<object>(json)).Content!.Power);
        }
        Assert.Equal(typeof(Uri), Read<Ship>($$"""{"Controller":"{{typeof(Uri).AssemblyQualifiedName}}"}""").Controller);
    }

    [Fact]
    public void ARenamedTypeKeepsItsNames()
    {
        var settings = Settings(new ListedTypes().Add<Ship>("Vessel").AddFormerName(typeof(Ship), "Old.Vessel, Old"));
        foreach (var name in new[] { "Vessel", "Old.Vessel, Old", "Old.Vessel, Old, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null", $"{typeof(Ship).FullName}, {typeof(Ship).Assembly.GetName().Name}" })
        {
            Assert.IsType<Ship>(JsonConvert.DeserializeObject<object>($$"""{"$type":"{{name}}"}""", settings));
        }
        Assert.Throws<ArgumentException>(() => new ListedTypes().AddFormerName(typeof(Ship), "Old.Vessel, Old"));
    }

    [Fact]
    public void ANameHasOneType()
    {
        Assert.Contains("\"Ship\"", Assert.Throws<ArgumentException>(() => Types().Add<Engine>("Ship")).Message);
        Assert.Contains("\"Ship\"", Assert.Throws<ArgumentException>(() => Types().Add<Ship>("Other")).Message);
        Assert.Throws<ArgumentException>(() => Types().AddValue(typeof(Engine), "Pilot"));
        Assert.Throws<ArgumentException>(() => new ListedTypes().Add(typeof(IPart), "IPart"));
        Assert.Throws<ArgumentException>(() => new ListedTypes().Add(typeof(Box<>), "Box"));
    }

    private const string NotLoaded = "System.Net.Mail.SmtpClient, System.Net.Mail";

    public static TheoryData<string, string> HostileFiles()
    {
        string process = typeof(ProcessStartInfo).FullName!, hostile = typeof(Hostile).FullName!, own = typeof(Hostile).Assembly.GetName().Name!;
        string Named(string type) => $$"""{"$type":"{{type}}","Command":"x","FileName":"x"}""";
        return new()
        {
            // By name
            { Named(process), process },
            { Named($"{process}, System.Diagnostics.Process"), process },
            { Named(typeof(ProcessStartInfo).AssemblyQualifiedName!), process },
            { Named($"{hostile}, {own}"), hostile },
            { Named(NotLoaded), NotLoaded },
            { Named("Hostile"), "Hostile" },
            { Named($"{typeof(Ship).FullName}, Other"), "Other" },
            { Named("Ship, Other"), "Ship, Other" },
            { Named("ship"), "ship" },
            { Named("Pilot"), "Pilot" }, // Only the name of a type
            { Named($"{typeof(Engine).FullName}, {own}"), nameof(Engine) }, // Only a part
            { Named($"{typeof(Box<>).FullName}[[{hostile}, {own}]], {own}"), hostile },
            { Named($"System.Collections.Generic.List`1[[{process}, System.Diagnostics.Process]], System.Private.CoreLib"), process },
            { $$"""{"$type":"{{hostile}}[], {{own}}","$values":[{}]}""", hostile },
            // Inside
            { $$"""{"$type":"Ship","Part":{{Named($"{hostile}, {own}")}} }""", hostile },
            { $$"""{"$type":"Ship","Extra":{{Named(process)}} }""", process },
            { $$"""{"$type":"Ship","Parts":[{"$type":"Ship","Part":{{Named($"{hostile}, {own}")}} }]}""", hostile },
            { $$"""{"$type":"Ship","ByName":{"a":{{Named(process)}} } }""", process },
            { $$"""{"$type":"Station","PresentList":[{{Named(process)}}]}""", process },
            // Without a name, where a member is declared with it
            { """{"$type":"Ship","Hostile":{"Command":"x"}}""", hostile },
            { """{"$type":"Ship","Hostiles":[{"Command":"x"}]}""", hostile },
            { """{"$type":"Ship","HostileBox":{"Content":{"Command":"x"}}}""", hostile },
            { """{"$type":"Station","Present":{"Command":"x"}}""", hostile }, // That is there already
            { """{"$type":"Ship","Action":{}}""", "System.Action" },
            // For the program to make
            { $$"""{"$type":"Ship","Controller":"{{typeof(HostileController).AssemblyQualifiedName}}"}""", nameof(HostileController) },
            { """{"$type":"Ship","Controllers":["Pilot","System.Diagnostics.Process, System.Diagnostics.Process"]}""", "System.Diagnostics.Process" },
            { """{"$type":"Ship","Controller":"Ship"}""", "Ship" },
        };
    }

    [Theory]
    [MemberData(nameof(HostileFiles))]
    public void NothingElseIsMade(string json, string named)
    {
        _ = Hostile.Present;
        Hostile.Touched = 0;

        var ex = Assert.ThrowsAny<JsonException>(() => Read<object>(json));

        Assert.True(ex.ToString().Contains(named), ex.ToString());
        Assert.Equal(0, Hostile.Touched);
        Assert.DoesNotContain(AppDomain.CurrentDomain.GetAssemblies(), a => a.GetName().Name == "System.Net.Mail");
    }

    [Fact]
    public void WhatCouldNotBeReadAgainIsNotWritten()
    {
        Assert.Contains(nameof(Hostile), Assert.ThrowsAny<JsonException>(() => JsonConvert.SerializeObject(new Ship { Extra = new Hostile() }, typeof(object), Settings())).Message);
        Assert.Contains(nameof(HostileController), Assert.ThrowsAny<JsonException>(() => JsonConvert.SerializeObject(new Ship { Controller = typeof(HostileController) }, typeof(object), Settings())).Message);
    }

        [Theory]
    [InlineData("""{"$id":"1","$type":"Ship","Part":{"$ref":"1"}}""")]
    [InlineData("""{"$type":"Ship","Parts":[{"$type":"Ship","$id":"1"},{"$ref":"1"}]}""")]
    [InlineData("""{"$type":"Ship","Engine":{"$ref":"1"}}""")]
    [InlineData("""{"$type":"Ship","Engine":{"$id":"1"}}""")]
    [InlineData("""{"$type":"Ship","Extra":{"$type":"List","$id":"1","$values":[{"$ref":"1"}]}}""")]
    public void NoObjectRefersToAnother(string json)
    {
        var error = Assert.ThrowsAny<JsonException>(() => Read<object>(json));
        Assert.Contains("can't have references", error.GetBaseException().Message);
    }

    public class ByType { public Dictionary<Type, string>? Names { get; set; } public IDictionary<Type, string>? Others { get; set; } }

    [Theory]
    [InlineData("Names")]
    [InlineData("Others")]
    public void NoTypeIsLookedUpForAKey(string member)
    {
        var settings = Settings(Types().Add<ByType>("ByType"));
        Assert.ThrowsAny<JsonException>(() => JsonConvert.DeserializeObject<ByType>($$"""{"{{member}}":{"{{NotLoaded}}":"x"} }""", settings));
        Assert.DoesNotContain(AppDomain.CurrentDomain.GetAssemblies(), a => a.GetName().Name == "System.Net.Mail");
    }

    [Fact]
    public void WhatWasReadCanBeChecked()
    {
        var settings = Settings(Types().AddCheck<Engine>(e => { if (e.Power > 100) throw new InvalidOperationException("Too much"); }));
        Assert.Equal(100, JsonConvert.DeserializeObject<Ship>("""{"Engine":{"Power":100}}""", settings)!.Engine!.Power);
        Assert.Equal("Too much", Assert.Throws<InvalidOperationException>(() => JsonConvert.DeserializeObject<Ship>("""{"Parts":[{"$type":"EngineBox","Content":{"Power":101}}]}""", settings)).Message);
    }

    [Fact]
    public void AListCanHaveThePartsOfAnother()
    {
        var settings = Settings(new ListedTypes().Add<Station>("Base").AddPartsOf(Types()));
        Assert.Equal(3, JsonConvert.DeserializeObject<Ship>("""{"Engine":{"Power":3}}""", settings)!.Engine!.Power);
        Assert.ThrowsAny<JsonException>(() => JsonConvert.DeserializeObject<object>("""{"$type":"Ship"}""", settings));
        Assert.ThrowsAny<JsonException>(() => JsonConvert.DeserializeObject<Ship>("""{"Hostile":{"Command":"x"}}""", settings));
    }

    [Fact]
    public void ANamedReferenceHasItsKey()
    {
        var reference = new LionFire.Referencing.NamedReference<Ship>("One");
        Assert.Equal("One", reference.Key);
        Assert.Equal("One", reference.Path);
        Assert.EndsWith(":One", reference.Url);
        Assert.Equal(reference, reference.Clone());
        Assert.Equal("Two", reference.CloneWithPath("Two").Key);
        Assert.Null(new LionFire.Referencing.NamedReference<Ship>().Key);
    }
}
