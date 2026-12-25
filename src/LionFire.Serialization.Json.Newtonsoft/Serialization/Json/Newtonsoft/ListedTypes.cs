#nullable enable
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace LionFire.Serialization.Json.Newtonsoft;

/// <summary>
/// The only types that JSON files can make objects of, for a program that reads files from others. Without it, a file can make an object of any
/// class that .NET finds (<see cref="KnownTypesBinder"/>). See <see cref="ApplyTo"/>.
/// </summary>
/// <remarks>
/// <para>
/// A file says in three ways what to make: by a name ("$type"), by filling in a member, which makes an object of the type the member is
/// declared with, and by the name of a type as the value of a member of type <see cref="Type"/>, for whatever the program does with it. Each way
/// has its own list, and a name is only ever looked up there. No name makes .NET look for a type or load an assembly.
/// </para>
/// <para>
/// The names are the list's own, so a class can be renamed or moved without breaking files. Files from before the list have .NET's names, which
/// are still read, for the types in the list only. When such a type is renamed or moved, give its former .NET name to <see cref="AddFormerName"/>.
/// </para>
/// <para>
/// An object can't refer to another in the file ("$ref"). So none contains itself, which would end a program that goes through it with a stack overflow.
/// </para>
/// </remarks>
public sealed class ListedTypes : ISerializationBinder
{
    private readonly Names objects = new();
    private readonly Names values = new();
    private readonly HashSet<Type> parts = [];
    private readonly List<(Type Type, Action<object> Check)> checks = [];

    /// <summary>Objects that a file can ask for by name</summary>
    public IReadOnlyDictionary<string, Type> Objects => objects.Types;
    /// <summary>Types that a file can only name</summary>
    public IReadOnlyDictionary<string, Type> Values => values.Types;

    /// <param name="name">What files call it: once it's in a file, it has to stay.</param>
    /// <exception cref="ArgumentException">The type or the name is in the list already.</exception>
    public ListedTypes Add(Type type, string name)
    {
        if (type.IsAbstract || type.ContainsGenericParameters) throw new ArgumentException($"There are no objects of type {type}.");
        objects.Add(type, name);
        return this;
    }

    public ListedTypes Add<T>(string name) => Add(typeof(T), name);

    /// <summary>
    /// Types that a file can only make where a member is declared with them, and not ask for by name. With a generic type definition, all of its
    /// types are meant. Not needed for structs and .NET's collections, which are always allowed there.
    /// </summary>
    public ListedTypes AddParts(params Type[] types)
    {
        parts.UnionWith(types);
        return this;
    }

    /// <summary>All of the types in another list, but as parts: for JSON that has names of its own, or fewer.</summary>
    public ListedTypes AddPartsOf(ListedTypes other)
    {
        parts.UnionWith(other.objects.Types.Values);
        parts.UnionWith(other.parts);
        return this;
    }

    /// <summary>Something to do with each <typeparamref name="T"/> once it was read, with all that is in it. If it throws, the file isn't read.</summary>
    public ListedTypes AddCheck<T>(Action<T> check)
    {
        checks.Add((typeof(T), o => check((T)o)));
        return this;
    }

    /// <summary>A type that a file can name as the value of a member of type <see cref="Type"/>. That makes no object of it, but the program may.</summary>
    /// <exception cref="ArgumentException">The type or the name is in the list already.</exception>
    public ListedTypes AddValue(Type type, string name)
    {
        values.Add(type, name);
        return this;
    }

    /// <summary>The name that .NET had for a type in the list before it was renamed or moved: "Namespace.Class, Assembly".</summary>
    public ListedTypes AddFormerName(Type type, string formerName)
    {
        if (!objects.TryAddFormerName(type, formerName) & !values.TryAddFormerName(type, formerName)) throw new ArgumentException($"{type} isn't in the list.");
        return this;
    }

    /// <summary>From now on, what is read with these settings can only have the types in the list. Add them all before the settings are used.</summary>
    /// <exception cref="ArgumentException">The settings' contract resolver isn't a <see cref="LionFireNewtonsoftJsonContractResolver"/>.</exception>
    public void ApplyTo(JsonSerializerSettings settings)
    {
        if (settings.ContractResolver is not LionFireNewtonsoftJsonContractResolver resolver) throw new ArgumentException($"The settings need a {nameof(LionFireNewtonsoftJsonContractResolver)}.");
        resolver.ListedTypes = this;
        settings.SerializationBinder = this;
        settings.Converters.Add(new TypeValueConverter(values));
        settings.ReferenceResolverProvider = static () => new NoReferences();
    }

    #region ISerializationBinder

    /// <exception cref="JsonSerializationException">The type isn't in the list.</exception>
    public Type BindToType(string? assemblyName, string typeName) => objects.Find(assemblyName == null ? typeName : $"{typeName}, {assemblyName}");

    /// <exception cref="JsonSerializationException">The type isn't in the list, so the file couldn't be read again.</exception>
    public void BindToName(Type serializedType, out string? assemblyName, out string? typeName)
    {
        assemblyName = null;
        typeName = objects.Find(serializedType);
    }

    #endregion

    /// <summary>Keeps a file from making or changing an object where a member is declared with a type that isn't in the list.</summary>
    internal void Restrict(JsonContract contract)
    {
        if (contract is JsonPrimitiveContract or JsonStringContract or JsonLinqContract || contract.Converter != null) return;
        if (!IsAllowed(contract.UnderlyingType) || contract is JsonDictionaryContract { DictionaryKeyType: { } key } && typeof(Type).IsAssignableFrom(key)) // Newtonsoft doesn't ask for keys, and has .NET look for the type
        {
            contract.Converter = new Refusal(contract.UnderlyingType); // Also asked for an object that the member has already
            return;
        }
        foreach (var (type, check) in checks) if (type.IsAssignableFrom(contract.UnderlyingType)) contract.OnDeserializedCallbacks.Add((o, _) => check(o));
    }

    private bool IsAllowed(Type type)
        => type.IsValueType || type.IsAbstract || type.IsArray || type == typeof(object) // Nothing is made of an abstract type, and of object only what $type names
        || type.Namespace?.StartsWith("System.Collections", StringComparison.Ordinal) == true
        || objects.Has(type) || parts.Contains(type) || type.IsGenericType && parts.Contains(type.GetGenericTypeDefinition());

    private sealed class Refusal(Type type) : JsonConverter
    {
        public override bool CanConvert(Type objectType) => false; // It is set where it belongs
        public override bool CanWrite => false;
        public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer) => throw new NotSupportedException();
        public override object? ReadJson(JsonReader reader, Type objectType, object? existingValue, JsonSerializer serializer)
            => reader.TokenType == JsonToken.Null ? null
                : throw new JsonSerializationException($"A file can't have a {type} here: it isn't in the program's list of types. Path '{reader.Path}'{(reader is IJsonLineInfo line && line.HasLineInfo() ? $", line {line.LineNumber}" : null)}.");
    }

    private sealed class NoReferences : IReferenceResolver
    {
        private static Exception Error(string reference) => new JsonSerializationException($"A file can't have references between its objects (\"$id\" and \"$ref\"), as with \"{reference}\".");
        public object ResolveReference(object context, string reference) => throw Error(reference);
        public void AddReference(object context, string reference, object value) => throw Error(reference);
        public string GetReference(object context, object value) => throw Error(value.ToString() ?? "");
        public bool IsReferenced(object context, object value) => false;
    }

    private sealed class TypeValueConverter(Names values) : JsonConverter
    {
        public override bool CanConvert(Type objectType) => typeof(Type).IsAssignableFrom(objectType);
        public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer) => writer.WriteValue(value == null ? null : values.Find((Type)value));
        public override object? ReadJson(JsonReader reader, Type objectType, object? existingValue, JsonSerializer serializer) => reader.TokenType switch
        {
            JsonToken.Null => null,
            JsonToken.String => values.Find((string)reader.Value!),
            _ => throw new JsonSerializationException($"The name of a type was expected. Path '{reader.Path}'."),
        };
    }

    private sealed class Names
    {
        // What .NET adds to the name of an assembly, also inside of generic arguments
        private static readonly Regex assemblyDetails = new(@", (Version|Culture|PublicKeyToken)=[^,\]]*", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly DefaultSerializationBinder dotNet = new();

        public Dictionary<string, Type> Types { get; } = [];
        private readonly Dictionary<Type, string> names = [];
        private readonly Dictionary<string, Type> formerNames = [];

        public void Add(Type type, string name)
        {
            if (names.TryGetValue(type, out var other)) throw new ArgumentException($"{type} is in the list already, as \"{other}\".");
            if (!Types.TryAdd(name, type)) throw new ArgumentException($"\"{name}\" is in the list already: {Types[name]}. It can't also mean {type}.");
            names.Add(type, name);
            dotNet.BindToName(type, out var assemblyName, out var typeName);
            formerNames.Add(Simplified($"{typeName}, {assemblyName}"), type);
        }

        public bool TryAddFormerName(Type type, string formerName)
        {
            if (!names.ContainsKey(type)) return false;
            formerNames.Add(Simplified(formerName), type);
            return true;
        }

        public bool Has(Type type) => names.ContainsKey(type);

        public Type Find(string name) => Types.TryGetValue(name, out var type) || formerNames.TryGetValue(Simplified(name), out type) ? type
            : throw new JsonSerializationException($"A file can't have the type \"{name}\": it isn't in the program's list of types.");

        public string Find(Type type) => names.GetValueOrDefault(type)
            ?? throw new JsonSerializationException($"{type} can't be saved, because it couldn't be loaded again. If files should have it, add it to the program's {nameof(ListedTypes)}.");

        private static string Simplified(string name) => assemblyDetails.Replace(name, "");
    }
}
