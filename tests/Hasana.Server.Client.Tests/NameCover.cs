using System.Reflection;
using System.Text.Json.Serialization;

namespace Hasana.Server.Client.Tests;

/// <summary>What stands for each text in the answers a device stores: the id recorded for it, or why everybody may read it, by the type that holds it and its property.</summary>
/// <param name="Reasons">The reasons, by property; a type without texts has none.</param>
internal sealed record NameCover(IReadOnlyDictionary<Type, IReadOnlyDictionary<string, string>> Reasons)
{
    /// <summary>What is wrong with the list for the answers of <paramref name="roots" />: each text, type and entry it misses or no longer needs, with what to do about it.</summary>
    public IReadOnlyList<string> FindGaps(IEnumerable<Type> roots)
    {
        HashSet<Type> reached = [];
        List<string> gaps = [];
        Queue<Type> waiting = new(roots.Select(ItemOf).Where(IsOwn));
        while (waiting.TryDequeue(out Type? type))
        {
            if (!reached.Add(type))
                continue;

            IReadOnlyDictionary<string, string>? listed = Reasons.GetValueOrDefault(type);
            if (listed is null)
                gaps.Add($"{type.Name} is new in an answer this device stores. Add it to COVER in NamedItemsTests with a reason for each of its texts, none when it has no text.");

            List<PropertyInfo> stored = type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(IsStored).ToList();
            List<string> texts = stored.Where(property => ItemOf(property.PropertyType) == typeof(string)).Select(property => property.Name).ToList();
            gaps.AddRange(texts.Where(text => listed?.ContainsKey(text) != true).Select(text =>
                $"{type.Name}.{text} is a text this device stores. When it can name something that not everybody may read, have the answer tell its id and record that id in NamedItems, or have NamedItems answer null. Then add it to COVER in NamedItemsTests with that id, or with why everybody may read it."));
            gaps.AddRange((listed?.Keys ?? []).Except(texts).Select(text => $"{type.Name}.{text} is no text any more. Remove it from COVER in NamedItemsTests."));
            foreach (Type nested in stored.Select(property => ItemOf(property.PropertyType)).Where(IsOwn))
                waiting.Enqueue(nested);
        }

        gaps.AddRange(Reasons.Keys.Except(reached).Select(type => $"{type.Name} is in no stored answer any more. Remove it from COVER in NamedItemsTests."));
        return gaps;
    }

    private static bool IsStored(PropertyInfo property) =>
        property.GetIndexParameters().Length == 0 && property.GetCustomAttribute<JsonIgnoreAttribute>() is null or { Condition: not JsonIgnoreCondition.Always };

    /// <summary>What a property of <paramref name="type" /> holds, one or many of.</summary>
    private static Type ItemOf(Type type)
    {
        if (type == typeof(string))
            return type;

        if (Nullable.GetUnderlyingType(type) is { } value)
            return value;

        if (type.GetInterfaces().Append(type).FirstOrDefault(face => face.IsGenericType && face.GetGenericTypeDefinition() == typeof(IReadOnlyDictionary<,>)) is { } map)
            return ItemOf(map.GetGenericArguments()[1]);

        Type? many = type.GetInterfaces().Append(type).FirstOrDefault(face => face.IsGenericType && face.GetGenericTypeDefinition() == typeof(IEnumerable<>));
        return many is null ? type : ItemOf(many.GetGenericArguments()[0]);
    }

    /// <summary>Whether <paramref name="type" /> has properties to look into: a type of Hasana's, or one that could hold anything.</summary>
    private static bool IsOwn(Type type) => !type.IsEnum && !type.IsPrimitive && type != typeof(string) && (type == typeof(object) || type.Namespace?.StartsWith("System", StringComparison.Ordinal) != true);
}
