// Based on https://blog.rsuter.com/advanced-newtonsoft-json-dynamically-rename-or-ignore-properties-without-changing-the-serialized-class/ which says to be based on an NSwag implementation, license MIT  https://github.com/RicoSuter/NSwag/blob/master/LICENSE.md
using Microsoft.Extensions.Configuration;
using LionFire.FlexObjects;
using LionFire.Applications.Hosting;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using System.Collections;
using LionFire.ExtensionMethods;
using System.Diagnostics;

namespace LionFire.Serialization.Json.Newtonsoft
{
    public class LionFireNewtonsoftJsonContractResolver : DefaultContractResolver
    {
        #region Parameters

        public LionSerializeContext SerializationPurpose { get; set; }

        /// <summary>If set, files can only make objects of these types. Set by <see cref="ListedTypes.ApplyTo"/>.</summary>
        internal ListedTypes ListedTypes { get; set; }

        #endregion

        #region Construction

        public LionFireNewtonsoftJsonContractResolver()
        {
        }

        #endregion

        #region (Public) Methods

        public void IgnoreProperty(Type type, params string[] jsonPropertyNames)
        {
            if (!_ignores.ContainsKey(type))
                _ignores[type] = new HashSet<string>();

            foreach (var prop in jsonPropertyNames)
                _ignores[type].Add(prop);
        }

        public void RenameProperty(Type type, string propertyName, string newJsonPropertyName)
        {
            if (!_renames.ContainsKey(type))
                _renames[type] = new Dictionary<string, string>();

            _renames[type][propertyName] = newJsonPropertyName;
        }

        #endregion

        #region (protected) IContractResolver Implementation

        protected override JsonContract CreateContract(Type objectType)
        {
            var contract = base.CreateContract(objectType);
            ListedTypes?.Restrict(contract);
            return contract;
        }

        protected override JsonProperty CreateProperty(MemberInfo member, MemberSerialization memberSerialization)
        {
            var property = base.CreateProperty(member, memberSerialization);

            if (IsIgnored(property.DeclaringType, property.PropertyName))
            {
                property.ShouldSerialize = i => false;
                property.Ignored = true;
                return property;
            }

            if (typeof(IEnumerable).IsAssignableFrom(property.PropertyType) || property.PropertyType.GetProperty("Count") != null)
            {
                var declaredRule = property.ShouldSerialize; // From the type's own ShouldSerialize*() method
                property.ShouldSerialize = o => declaredRule?.Invoke(o) != false && !IsEmptyOrNullCollection(property, o);

                if (property.PropertyType != typeof(string))
                {
                    // An empty collection isn't written, so a missing one is empty and not null: leave what the constructor made.
                    property.DefaultValueHandling = DefaultValueHandling.Include;
                    // What was read replaces the items that the constructor put in, instead of following them.
                    if (property.Writable && IsPlainCollection(property.PropertyType)) property.ObjectCreationHandling ??= ObjectCreationHandling.Replace;
                }
            }

            // The counterpart of Newtonsoft's ShouldSerialize*(), which it has no convention for
            if (member.DeclaringType.GetMethod("ShouldDeserialize" + member.Name, Type.EmptyTypes) is { } shouldDeserialize && shouldDeserialize.ReturnType == typeof(bool))
            {
                property.ShouldDeserialize = o => (bool)shouldDeserialize.Invoke(o, null);
            }

            if (IsRenamed(property.DeclaringType, property.PropertyName, out var newJsonPropertyName))
            {
                property.PropertyName = newJsonPropertyName;
            }

            // A set-only property (a shorthand that sets others) is never written, so missing says nothing: don't "populate" it with its default.
            if (!property.Readable) property.DefaultValueHandling = DefaultValueHandling.Include;

            return property;
        }

        #endregion

        #region (Private) Implementation

        private readonly Dictionary<Type, HashSet<string>> _ignores = new Dictionary<Type, HashSet<string>>();
        private readonly Dictionary<Type, Dictionary<string, string>> _renames = new Dictionary<Type, Dictionary<string, string>>();

        private bool IsIgnored(Type type, string jsonPropertyName)
        {
            var propertyInfo = type.GetProperties().SingleOrDefault(p => p.Name == jsonPropertyName && p.DeclaringType == type);
            if (propertyInfo?.ShouldSerialize(SerializationPurpose) == false) return true;

            if (!_ignores.ContainsKey(type))
                return false;

            return _ignores[type].Contains(jsonPropertyName);
        }

        private bool IsRenamed(Type type, string jsonPropertyName, out string newJsonPropertyName)
        {
            Dictionary<string, string> renames;

            if (!_renames.TryGetValue(type, out renames) || !renames.TryGetValue(jsonPropertyName, out newJsonPropertyName))
            {
                newJsonPropertyName = null;
                return false;
            }

            return true;
        }


        private static bool IsPlainCollection(Type type) => type.IsArray || type.IsGenericType && PlainCollections.Contains(type.GetGenericTypeDefinition());
        private static readonly HashSet<Type> PlainCollections = new() { typeof(IEnumerable<>), typeof(List<>), typeof(HashSet<>), typeof(SortedSet<>) };

        private bool IsEmptyOrNullCollection(JsonProperty property, object target)
        {
            if (target == null) return false;
            var value = property.ValueProvider.GetValue(target);

            if (value == null) return true;
            if (value is ICollection c) return c.Count == 0;

            // An enumerable serialized as an object ([JsonObject]) has data beyond its items: an instantiation enumerates
            // its children, and having none doesn't make it empty.
            if (value is IEnumerable && ResolveContract(value.GetType()) is JsonObjectContract) return false;

            if (value is IEnumerable e) return !e.Any();


            var countProp = property.PropertyType.GetProperty("Count");
            if (countProp != null)
            {
                return 0 == (int)countProp.GetValue(value, null);
            }

            Debug.WriteLine($"[warning] IsEmptyOrNullCollection: don't know how to determine if property {target.GetType().FullName}.{property.PropertyName} of type {value.GetType().FullName} is an empty collection.");

            return false;
        }
        #endregion
    }

}