using LionFire.Structures;
using Newtonsoft.Json;
using System;
using System.Diagnostics;

namespace LionFire.Assets
{
    public class KeyableConverter : JsonConverter
    {
        public override bool CanConvert(Type objectType)
            => typeof(IKeyable<string>).IsAssignableFrom(objectType) && !objectType.IsInterface && !objectType.IsAbstract;

        //static ConcurrentDictionary<Type, MethodInfo> FromKeyMethods { get; } = new ConcurrentDictionary<Type, MethodInfo>();

        public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
        {
            if (reader.TokenType == JsonToken.Null) return null; // Not a handle that has no key

            var result = (IKeyable<string>)existingValue;
#if DEBUG
            if (result != null && result.Key != reader.Value as string)
            {
                Debug.WriteLine($"[deserialize] {this.GetType().Name} overwriting existing object of type {existingValue.GetType().Name}: {result.Key} => {reader.Value}");
            }
#endif

            //result ??= (IKeyable<string>)Activator.CreateInstance(objectType);
            result = (IKeyable<string>)Activator.CreateInstance(objectType);

            if (reader.TokenType == JsonToken.StartObject && result is IInlineValueHandle inline)
            {
                inline.InlineValue = serializer.Deserialize(reader, inline.InlineValueType);
                return result;
            }

            result.Key = reader.Value as string;
            return result;
        }
        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
        {
            var key = ((IKeyed<string>)value).Key;
            if (key == null && value is IInlineValueHandle { InlineValue: { } inlineValue } inline)
            {
                serializer.Serialize(writer, inlineValue, inline.InlineValueType);
                return;
            }
            writer.WriteValue(key);
        }
    }

    /// <summary>A handle that can also be made from an object that has no key (yet). Then the object itself is written in its place.</summary>
    internal interface IInlineValueHandle
    {
        Type InlineValueType { get; }
        object InlineValue { get; set; }
    }
}
