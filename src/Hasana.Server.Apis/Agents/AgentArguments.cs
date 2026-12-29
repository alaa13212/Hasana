using System.Reflection;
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

    /// <summary>The first argument of <paramref name="call" /> its tool cannot take, with what it takes; null when it takes them all.</summary>
    public static string? FindWrong(CallToolRequestParams? call)
    {
        if (call is null || !TOOLS.TryGetValue(call.Name, out AgentTool? tool))
            return null;

        IDictionary<string, JsonElement> given = call.Arguments ?? new Dictionary<string, JsonElement>();
        foreach (ParameterInfo parameter in tool.Arguments)
        {
            string name = parameter.Name!;
            string? wrong = given.TryGetValue(name, out JsonElement value)
                ? FindWrong(value, new Taken(name, parameter.ParameterType, new NullabilityInfoContext().Create(parameter).WriteState != NullabilityState.NotNull))
                : parameter.HasDefaultValue ? null : Missing(name, parameter.ParameterType);
            if (wrong is not null)
                return $"Wrong argument {wrong}{Unknown(tool, given.Keys)}";
        }

        return null;
    }

    private static string Unknown(AgentTool tool, IEnumerable<string> given)
    {
        string[] unknown = given.Except(tool.Arguments.Select(parameter => parameter.Name!)).ToArray();
        return unknown is [] ? string.Empty : $" The tool has no argument {string.Join(", ", unknown)}.";
    }

    private static string Missing(string name, Type type) => $"{name}: required, {WordsOf(type)}.";

    private static string Wrong(string name, Type type) => $"{name}: takes {WordsOf(type)}.";

    /// <summary>What is wrong with <paramref name="value" />, or with the first part of it that is not what <paramref name="taken" /> says.</summary>
    private static string? FindWrong(JsonElement value, Taken taken)
    {
        if (value.ValueKind == JsonValueKind.Null)
            return taken.IsNullable ? null : Wrong(taken.Name, taken.Type);

        JsonTypeInfo info = InfoOf(taken.Type);
        string? part = (info.Kind, value.ValueKind) switch
        {
            (JsonTypeInfoKind.Object, JsonValueKind.Object) => FindWrongProperty(value, taken),
            (JsonTypeInfoKind.Enumerable, JsonValueKind.Array) => value.EnumerateArray()
                .Select((item, index) => FindWrong(item, new Taken($"{taken.Name}[{index}]", info.ElementType!, !info.ElementType!.IsValueType || Nullable.GetUnderlyingType(info.ElementType!) is not null))).FirstOrDefault(wrong => wrong is not null),
            _ => null,
        };
        return part ?? (CanRead(value, info) ? null : Wrong(taken.Name, taken.Type));
    }

    private static string? FindWrongProperty(JsonElement value, Taken taken)
    {
        Dictionary<string, JsonElement> given = new(StringComparer.OrdinalIgnoreCase);
        foreach (JsonProperty property in value.EnumerateObject())
            given[property.Name] = property.Value;

        return InfoOf(taken.Type).Properties.Where(IsTaken).Select(property => given.TryGetValue(property.Name, out JsonElement part)
                ? FindWrong(part, new Taken($"{taken.Name}.{property.Name}", property.PropertyType, property.AssociatedParameter?.IsNullable ?? property.IsSetNullable))
                : IsRequired(property) ? Missing($"{taken.Name}.{property.Name}", property.PropertyType) : null)
            .FirstOrDefault(wrong => wrong is not null);
    }

    private static bool CanRead(JsonElement value, JsonTypeInfo info)
    {
        try
        {
            value.Deserialize(info);
            return true;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or FormatException or InvalidOperationException or NotSupportedException)
        {
            return false;
        }
    }

    private static bool IsTaken(JsonPropertyInfo property) => property.Set is not null || property.AssociatedParameter is not null;

    private static bool IsRequired(JsonPropertyInfo property) => property.IsRequired || property.AssociatedParameter is { HasDefaultValue: false, IsNullable: false };

    private static JsonTypeInfo InfoOf(Type type) => McpJsonUtilities.DefaultOptions.GetTypeInfo(type);

    /// <summary>What a value of <paramref name="type" /> is written as.</summary>
    private static string WordsOf(Type type)
    {
        Type plain = Nullable.GetUnderlyingType(type) ?? type;
        JsonTypeInfo info = InfoOf(plain);
        if (plain.IsEnum)
            return $"one of {string.Join(", ", Enum.GetNames(plain))}";
        if (info.Kind == JsonTypeInfoKind.Enumerable)
            return $"a list, each {WordsOf(info.ElementType!)}";
        if (info.Kind == JsonTypeInfoKind.Object)
            return $"an object with {string.Join(", ", info.Properties.Where(IsTaken).Select(property => property.Name))}";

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

    /// <summary>An argument or a part of one by its name, such as <c>dates.due.date</c>: the type it takes, and whether it takes null.</summary>
    private readonly record struct Taken(string Name, Type Type, bool IsNullable);
}
