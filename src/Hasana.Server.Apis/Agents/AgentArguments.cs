using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Hasana.Application.Agents.Tools;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;

namespace Hasana.Server.Apis.Agents;

/// <summary>What is wrong with the arguments of a tool call.</summary>
internal static class AgentArguments
{
    private static readonly Dictionary<string, AgentTool> TOOLS = AgentTool.All.ToDictionary(tool => tool.Name);

    /// <summary>The first argument of <paramref name="call" /> its tool cannot take, with what it takes, and those the tool does not have; null when it takes them all.</summary>
    public static string? FindWrong(CallToolRequestParams? call)
    {
        if (call is null || !TOOLS.TryGetValue(call.Name, out AgentTool? tool))
            return null;

        IDictionary<string, JsonElement> given = call.Arguments ?? new Dictionary<string, JsonElement>();
        string? wrong = tool.Arguments
            .Select(argument => FindWrong(given.TryGetValue(argument.Name!, out JsonElement value) ? value : null, new Taken(argument.Name!, argument.ParameterType, AgentToolArguments.IsRequired(argument))))
            .FirstOrDefault(found => found is not null);
        Unknown[] unknown = FindUnknown(tool, given).ToArray();
        if (wrong is not null)
            return $"Wrong argument {wrong}{WordsOf(unknown)}";

        return unknown is [{ } first, .. { } others] ? $"Wrong argument {first.Name}: no such argument; {first.Holder} takes {first.Known}.{WordsOf(others)}" : null;
    }

    private static string WordsOf(Unknown[] unknown) => unknown is [] ? string.Empty : $" The tool has no argument {string.Join(", ", unknown.Select(argument => argument.Name))}.";

    /// <summary>What is wrong with <paramref name="given" />, or with the first part of it that is not what <paramref name="taken" /> says; null stands for nothing given.</summary>
    private static string? FindWrong(JsonElement? given, Taken taken)
    {
        if (given is not { } value)
            return taken.IsMissedUnseen ? Missing(taken) : null;

        bool isReadable = taken.IsReadable || CanRead(value, taken.Type);
        if (value.ValueKind == JsonValueKind.Null)
            return !isReadable ? Wrong(taken) : taken.IsMissedUnseen ? Missing(taken) : null;

        return FindWrongPart(value, taken with { IsReadable = isReadable }) ?? (isReadable ? null : Wrong(taken));
    }

    private static string? FindWrongPart(JsonElement value, Taken taken)
    {
        JsonTypeInfo info = InfoOf(taken.Type);
        IEnumerable<string?> parts = (info.Kind, value.ValueKind) switch
        {
            (JsonTypeInfoKind.Object, JsonValueKind.Object) => PartsOf(info).Select(part =>
                FindWrong(PartOf(value, part), new Taken($"{taken.Name}.{part.Name}", part.PropertyType, AgentToolArguments.IsRequired(part), taken.IsReadable))),
            (JsonTypeInfoKind.Enumerable, JsonValueKind.Array) => value.EnumerateArray().Select((item, index) =>
                FindWrong(item, new Taken($"{taken.Name}[{index}]", info.ElementType!, IsReadable: taken.IsReadable))),
            _ => [],
        };
        return parts.FirstOrDefault(wrong => wrong is not null);
    }

    private static IEnumerable<Unknown> FindUnknown(AgentTool tool, IDictionary<string, JsonElement> given)
    {
        Dictionary<string, Type> known = tool.Arguments.ToDictionary(argument => argument.Name!, argument => argument.ParameterType);
        return given.SelectMany(argument => known.TryGetValue(argument.Key, out Type? type)
            ? FindUnknown(argument.Value, new Taken(argument.Key, type))
            : [new Unknown(argument.Key, "the tool", known.Count == 0 ? "none" : string.Join(", ", known.Keys))]);
    }

    /// <summary>The parts of <paramref name="value" /> that the type of <paramref name="taken" /> does not have.</summary>
    private static IEnumerable<Unknown> FindUnknown(JsonElement value, Taken taken)
    {
        JsonTypeInfo info = InfoOf(taken.Type);
        return (info.Kind, value.ValueKind) switch
        {
            (JsonTypeInfoKind.Object, JsonValueKind.Object) => value.EnumerateObject().SelectMany(given => PartsOf(info).FirstOrDefault(part => IsNamed(given, part)) is { } known
                ? FindUnknown(given.Value, new Taken($"{taken.Name}.{known.Name}", known.PropertyType))
                : [new Unknown($"{taken.Name}.{given.Name}", taken.Name, NamesOf(info))]),
            (JsonTypeInfoKind.Enumerable, JsonValueKind.Array) => value.EnumerateArray().SelectMany((item, index) => FindUnknown(item, new Taken($"{taken.Name}[{index}]", info.ElementType!))),
            _ => [],
        };
    }

    private static string Missing(Taken taken) => $"{taken.Name}: required, {WordsOf(taken.Type)}.";

    private static string Wrong(Taken taken) => $"{taken.Name}: takes {WordsOf(taken.Type)}.";

    private static IEnumerable<JsonPropertyInfo> PartsOf(JsonTypeInfo info) => info.Properties.Where(AgentToolArguments.IsTaken);

    private static string NamesOf(JsonTypeInfo info) => string.Join(", ", PartsOf(info).Select(part => part.Name));

    /// <summary>The value <paramref name="holder" /> gives for <paramref name="part" />, the last of several; null when it gives none.</summary>
    private static JsonElement? PartOf(JsonElement holder, JsonPropertyInfo part) =>
        holder.EnumerateObject().Where(given => IsNamed(given, part)).Select(given => (JsonElement?)given.Value).LastOrDefault();

    private static bool IsNamed(JsonProperty given, JsonPropertyInfo part) =>
        given.Name.Equals(part.Name, part.Options.PropertyNameCaseInsensitive ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static bool CanRead(JsonElement value, Type type)
    {
        try
        {
            value.Deserialize(McpJsonUtilities.DefaultOptions.GetTypeInfo(type));
            return true;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or FormatException or InvalidOperationException or NotSupportedException)
        {
            return false;
        }
    }

    private static Type Plain(Type type) => Nullable.GetUnderlyingType(type) ?? type;

    private static JsonTypeInfo InfoOf(Type type) => McpJsonUtilities.DefaultOptions.GetTypeInfo(Plain(type));

    /// <summary>What a value of <paramref name="type" /> is written as.</summary>
    private static string WordsOf(Type type)
    {
        Type plain = Plain(type);
        JsonTypeInfo info = InfoOf(plain);
        if (plain.IsEnum)
            return $"one of {string.Join(", ", Enum.GetNames(plain))}";
        if (info.Kind == JsonTypeInfoKind.Enumerable)
            return $"a list, each {WordsOf(info.ElementType!)}";
        if (info.Kind == JsonTypeInfoKind.Object)
            return $"an object with {NamesOf(info)}";

        return plain switch
        {
            _ when plain == typeof(long) || plain == typeof(int) => "a whole number",
            _ when plain == typeof(decimal) || plain == typeof(double) => "a number",
            _ when plain == typeof(bool) => "true or false",
            _ when plain == typeof(DateOnly) => "a date as yyyy-MM-dd",
            _ when plain == typeof(Guid) => "a UUID",
            _ => "a text",
        };
    }

    /// <summary>An argument or a part of one by its name, such as <c>dates.due.date</c>: the type it takes, whether it must be given, and whether what holds it is known to be readable.</summary>
    private readonly record struct Taken(string Name, Type Type, bool IsRequired = false, bool IsReadable = false)
    {
        /// <summary>Whether it must be given and the tool cannot tell when it is not, as it can of a nullable value.</summary>
        public bool IsMissedUnseen => IsRequired && Nullable.GetUnderlyingType(Type) is null;
    }

    /// <summary>An argument or a part of one that a tool does not have, with what would hold it and the names known there.</summary>
    private readonly record struct Unknown(string Name, string Holder, string Known);
}
