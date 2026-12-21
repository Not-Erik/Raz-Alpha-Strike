using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using Newtonsoft.Json.Linq;

namespace AlphaStrike.Battlefield
{
    // The wire format resolves only known field shapes and simulation types. It never loads an assembly
    // or executes a converter, type constructor, callback or delegate named in the file.
    internal sealed class BattleCheckpointCodec
    {
        private const int MaxObjects = 120000;
        private const int MaxCollection = 20000;
        private const int MaxDepth = 64;
        private static readonly Type[] Containers =
        {
            typeof(List<>), typeof(Dictionary<,>), typeof(HashSet<>), typeof(Queue<>), typeof(Stack<>),
            typeof(ReadOnlyCollection<>), typeof(ReadOnlyDictionary<,>), typeof(Nullable<>),
            typeof(ValueTuple<>), typeof(ValueTuple<,>), typeof(ValueTuple<,,>), typeof(ValueTuple<,,,>),
            typeof(ValueTuple<,,,,>), typeof(ValueTuple<,,,,,>), typeof(ValueTuple<,,,,,,>), typeof(ValueTuple<,,,,,,,>)
        };
        private static readonly Type[] Signatures = { typeof(IReadOnlyList<>), typeof(IReadOnlyDictionary<,>), typeof(Action<>) };
        private static readonly Type[] Scalars = { typeof(bool), typeof(byte), typeof(sbyte), typeof(short), typeof(ushort),
            typeof(int), typeof(uint), typeof(long), typeof(ulong), typeof(float), typeof(double), typeof(decimal), typeof(string), typeof(Guid) };
        private static readonly Dictionary<string, Type> Types = typeof(BattleTurn).Assembly.GetTypes()
            .Where(type => (type.IsValueType || type.IsClass && !type.IsAbstract) && !type.ContainsGenericParameters &&
                !typeof(Delegate).IsAssignableFrom(type) && type.Namespace == "AlphaStrike.Battlefield" && !type.Name.StartsWith("<", StringComparison.Ordinal))
            .Append(typeof(ArmyBattleForce)).Append(typeof(ForceGroup)).Concat(Containers).Concat(Signatures).Concat(Scalars).ToDictionary(type => type.FullName, StringComparer.Ordinal);

        private readonly JArray objects;
        private readonly Dictionary<object, int> written = new(new Identity());
        private readonly Dictionary<Type, FieldInfo[]> fields = new();
        private readonly object[] restored;
        private readonly bool[] reading;

        private BattleCheckpointCodec(JArray objects)
        {
            this.objects = objects;
            if (objects.Count > MaxObjects) throw Invalid("Too many snapshot objects.");
            restored = new object[objects.Count];
            reading = new bool[objects.Count];
        }

        internal static string CaptureText(params object[] roots) => Capture(roots).ToString(Newtonsoft.Json.Formatting.None);
        internal static object[] RestoreText(string data, params Type[] types) => Restore(JObject.Parse(data), types);

        internal static JObject Capture(params object[] roots)
        {
            var codec = new BattleCheckpointCodec(new JArray());
            var values = new JArray();
            foreach (var root in roots) values.Add(codec.Encode(root, 0));
            return new JObject { ["roots"] = values, ["objects"] = codec.objects };
        }

        internal static object[] Restore(JObject data, params Type[] rootTypes)
        {
            if (data?["objects"] is not JArray nodes || data["roots"] is not JArray roots || roots.Count != rootTypes.Length)
                throw Invalid("Invalid checkpoint graph.");
            var codec = new BattleCheckpointCodec(nodes);
            return roots.Select((root, index) => codec.Decode(root, rootTypes[index], 0)).ToArray();
        }

        private JToken Encode(object value, int depth)
        {
            if (depth > MaxDepth) throw Invalid("Checkpoint nesting limit exceeded.");
            if (value == null) return JValue.CreateNull();
            var type = value.GetType();
            if (Scalar(type)) return type.IsEnum ? new JValue(value.ToString()) : new JValue(value);
            if (type.IsValueType) return WriteFields(value, type, depth);
            if (written.TryGetValue(value, out int existing)) return new JValue(existing);
            if (objects.Count >= MaxObjects) throw Invalid("Too many snapshot objects.");
            int id = objects.Count;
            var node = new JObject { ["type"] = Describe(type) };
            objects.Add(node);
            written.Add(value, id);
            var generic = Generic(type);
            if (generic == typeof(ReadOnlyCollection<>) || generic == typeof(ReadOnlyDictionary<,>))
                node["value"] = Encode(WrapperField(type).GetValue(value), depth + 1);
            else if (type.IsArray || generic != null && Containers.Contains(generic))
            {
                var list = new JArray();
                if (value is Array array)
                    node["lengths"] = new JArray(Enumerable.Range(0, array.Rank).Select(array.GetLength));
                if (value is IDictionary dictionary)
                    foreach (DictionaryEntry entry in dictionary)
                        list.Add(new JArray(Encode(entry.Key, depth + 1), Encode(entry.Value, depth + 1)));
                else
                    foreach (var item in (IEnumerable)value) list.Add(Encode(item, depth + 1));
                if (list.Count > MaxCollection) throw Invalid("Snapshot collection limit exceeded.");
                node["value"] = list;
            }
            else node["value"] = WriteFields(value, type, depth);
            return new JValue(id);
        }

        private JObject WriteFields(object instance, Type type, int depth)
        {
            var row = new JObject();
            foreach (var field in Fields(type))
                row.Add(field.Name, Encode(field.GetValue(instance), depth + 1));
            return row;
        }

        private object Decode(JToken value, Type type, int depth)
        {
            if (depth > MaxDepth) throw Invalid("Checkpoint nesting limit exceeded.");
            var nullable = Nullable.GetUnderlyingType(type);
            if (value == null || value.Type == JTokenType.Null)
                return nullable != null || !type.IsValueType ? null : throw Invalid("Missing checkpoint value.");
            type = nullable ?? type;
            if (Scalar(type))
            {
                if (type.IsEnum)
                    return Enum.TryParse(type, (string)value, false, out var parsed) ? parsed : throw Invalid("Unknown checkpoint enum.");
                return value.ToObject(type);
            }
            if (type.IsValueType) return ReadFields(Activator.CreateInstance(type), value, type, depth);
            if (value.Type != JTokenType.Integer || (int)value is < 0 or >= MaxObjects || (int)value >= objects.Count)
                throw Invalid("Invalid checkpoint object reference.");
            int id = (int)value;
            var node = objects[id] as JObject ?? throw Invalid("Invalid checkpoint object.");
            if (restored[id] != null)
                return type.IsInstanceOfType(restored[id]) ? restored[id] : throw Invalid("Mismatched snapshot reference.");
            if (reading[id]) throw Invalid("Invalid cycle through a read-only collection.");
            reading[id] = true;
            var actual = Resolve(node["type"], 0);
            if (actual.IsInterface || typeof(Delegate).IsAssignableFrom(actual) || !type.IsAssignableFrom(actual)) throw Invalid("Mismatched snapshot type.");
            var generic = Generic(actual);
            var data = node["value"];
            if (generic == typeof(ReadOnlyCollection<>) || generic == typeof(ReadOnlyDictionary<,>))
            {
                var parent = Decode(data, WrapperField(actual).FieldType, depth + 1);
                restored[id] = Activator.CreateInstance(actual, parent);
            }
            else if (actual.IsArray || generic != null && Containers.Contains(generic))
            {
                if (data is not JArray list || list.Count > MaxCollection) throw Invalid("Invalid snapshot collection.");
                if (actual.IsArray)
                {
                    if (node["lengths"] is not JArray dimensions || dimensions.Count != actual.GetArrayRank())
                        throw Invalid("Invalid snapshot array shape.");
                    var lengths = dimensions.Select(x => (int)x).ToArray();
                    long size = 1;
                    foreach (int length in lengths)
                    {
                        if (length < 0 || length > MaxCollection || (size *= length) > MaxCollection) throw Invalid("Invalid snapshot array size.");
                    }
                    if (size != list.Count) throw Invalid("Snapshot array count differs from its shape.");
                    var element = actual.GetElementType();
                    var array = Array.CreateInstance(element, lengths);
                    restored[id] = array;
                    var indices = new int[lengths.Length];
                    for (int offset = 0; offset < list.Count; offset++)
                    {
                        int index = offset;
                        for (int axis = indices.Length - 1; axis >= 0; axis--)
                        { indices[axis] = index % lengths[axis]; index /= lengths[axis]; }
                        array.SetValue(Decode(list[offset], element, depth + 1), indices);
                    }
                }
                else
                {
                    var collection = Activator.CreateInstance(actual);
                    restored[id] = collection;
                    var args = actual.GetGenericArguments();
                    if (collection is IDictionary dictionary)
                        foreach (var entry in list)
                        {
                            if (entry is not JArray pair || pair.Count != 2) throw Invalid("Invalid snapshot dictionary entry.");
                            dictionary.Add(Decode(pair[0], args[0], depth + 1), Decode(pair[1], args[1], depth + 1));
                        }
                    else
                    {
                        var append = actual.GetMethod(generic == typeof(Queue<>) ? "Enqueue" : generic == typeof(Stack<>) ? "Push" : "Add", args);
                        var order = generic == typeof(Stack<>) ? list.Reverse() : (IEnumerable<JToken>)list;
                        foreach (var item in order) append.Invoke(collection, new[] { Decode(item, args[0], depth + 1) });
                    }
                }
            }
            else
            {
                var instance = FormatterServices.GetUninitializedObject(actual);
                restored[id] = instance;
                ReadFields(instance, data, actual, depth);
            }
            reading[id] = false;
            return restored[id];
        }

        private object ReadFields(object instance, JToken value, Type type, int depth)
        {
            var layout = Fields(type);
            if (value is not JObject row || row.Count > layout.Length) throw Invalid("Checkpoint field layout has changed.");
            int missingOptional = 0;
            foreach (var field in layout)
            {
                if (!row.TryGetValue(field.Name, out var member))
                {
                    if (field.IsDefined(typeof(CheckpointOptionalAttribute), false)) { missingOptional++; continue; }
                    throw Invalid("Checkpoint field layout has changed.");
                }
                field.SetValue(instance, Decode(member, field.FieldType, depth + 1));
            }
            if (row.Count != layout.Length - missingOptional) throw Invalid("Checkpoint field layout has changed.");
            return instance;
        }

        private FieldInfo[] Fields(Type type)
        {
            if (fields.TryGetValue(type, out var list)) return list;
            var result = new List<FieldInfo>();
            for (var owner = type; owner != null && owner != typeof(object); owner = owner.BaseType)
                result.AddRange(owner.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .Where(field => !typeof(Delegate).IsAssignableFrom(field.FieldType)));
            return fields[type] = result.OrderBy(field => field.Name, StringComparer.Ordinal).ToArray();
        }

        private static FieldInfo WrapperField(Type type) => type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(field => field.FieldType.IsGenericType && (field.FieldType.GetGenericTypeDefinition() ==
                (Generic(type) == typeof(ReadOnlyCollection<>) ? typeof(IList<>) : typeof(IDictionary<,>))));

        private static JToken Describe(Type type)
        {
            if (type.IsArray) return new JArray(type.GetArrayRank(), Describe(type.GetElementType()));
            var generic = Generic(type);
            var name = (generic ?? type).FullName;
            if (!Types.ContainsKey(name)) throw Invalid($"Checkpoint type {name} is unavailable.");
            return generic == null ? new JValue(name) : new JArray(new[] { new JValue(name) as JToken }.Concat(type.GetGenericArguments().Select(Describe)));
        }

        private static Type Resolve(JToken token, int depth)
        {
            if (depth >= 16 || token == null) throw Invalid("Invalid snapshot type.");
            if (token.Type == JTokenType.String && Types.TryGetValue((string)token, out var exact) && !exact.ContainsGenericParameters)
                return exact;
            if (token is JArray value && value.Count > 1)
            {
                if (value.Count == 2 && value[0].Type == JTokenType.Integer)
                    return (int)value[0] switch
                    {
                        1 => Resolve(value[1], depth + 1).MakeArrayType(),
                        2 => Resolve(value[1], depth + 1).MakeArrayType(2),
                        _ => throw Invalid("Unsupported snapshot array rank.")
                    };
                if (Types.TryGetValue((string)value[0], out var generic) && (Containers.Contains(generic) || Signatures.Contains(generic)) &&
                    generic.GetGenericArguments().Length == value.Count - 1)
                    return generic.MakeGenericType(value.Skip(1).Select(item => Resolve(item, depth + 1)).ToArray());
            }
            throw Invalid("Unknown snapshot type.");
        }

        private static Type Generic(Type type) => type.IsGenericType ? type.GetGenericTypeDefinition() : null;
        private static bool Scalar(Type type) => type.IsEnum || Scalars.Contains(type);
        private static InvalidDataException Invalid(string message) => new(message);

        private sealed class Identity : IEqualityComparer<object>
        {
            public new bool Equals(object left, object right) => ReferenceEquals(left, right);
            public int GetHashCode(object value) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value);
        }
    }
}
