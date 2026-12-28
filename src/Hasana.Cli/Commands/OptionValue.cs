using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Hasana.Application.Agents;
using ModelContextProtocol;

namespace Hasana.Cli.Commands;

/// <summary>How the values of one type are written on a command line.</summary>
internal sealed class OptionValue
{
    private const char FILE_MARK = '@';
    private const string FROM_INPUT = "@-";
    private const int SHAPE_DEPTH = 4;

    private readonly Type _element;

    /// <summary>Whether several values make a list.</summary>
    public bool IsList { get; }

    public bool IsSwitch => !IsList && _element == typeof(bool);

    /// <summary>What to write for one value.</summary>
    public string Shape => ShapeOf(_element);

    public OptionValue(Type type)
    {
        JsonTypeInfo info = InfoOf(type);
        IsList = info.Kind == JsonTypeInfoKind.Enumerable;
        _element = Plain(IsList ? info.ElementType! : type);
    }

    /// <summary>Whether values of <paramref name="type" /> are JSON objects.</summary>
    public static bool IsObject(Type type) => InfoOf(type).Kind == JsonTypeInfoKind.Object;

    /// <summary>The JSON of <paramref name="values" />; throws a <see cref="FormatException" /> or what reading a file or JSON throws.</summary>
    public JsonNode? Read(IReadOnlyList<string> values, TextReader input)
    {
        if (!IsList)
            return ReadOne(values[0], input);

        if (values is [{ } only] && _element != typeof(string) && Text(only, input) is { } text && text.TrimStart().StartsWith('['))
            return JsonNode.Parse(text);

        return new JsonArray([.. values.Select(value => ReadOne(value, input))]);
    }

    private static Type Plain(Type type) => Nullable.GetUnderlyingType(type) ?? type;

    private static JsonTypeInfo InfoOf(Type type) => McpJsonUtilities.DefaultOptions.GetTypeInfo(Plain(type));

    private static string ShapeOf(Type type)
    {
        if (type == typeof(AgentFile))
            return "<path of a file>";
        if (type == typeof(AgentLink))
            return "<address or JSON {\"url\": <text>, \"name\": <text>}>";

        return IsObject(type) ? $"<JSON {JsonShapeOf(type, SHAPE_DEPTH)}>" : JsonShapeOf(type, SHAPE_DEPTH);
    }

    /// <summary>The JSON of <paramref name="type" /> with the kind of each value, <paramref name="depth" /> objects deep.</summary>
    private static string JsonShapeOf(Type type, int depth)
    {
        Type plain = Plain(type);
        JsonTypeInfo info = InfoOf(plain);
        if (plain.IsEnum)
            return string.Join('|', Enum.GetNames(plain));
        if (plain == typeof(bool))
            return "true|false";
        if (IsNumber(plain))
            return "<number>";
        if (plain == typeof(DateOnly))
            return "<yyyy-MM-dd>";
        if (info.Kind == JsonTypeInfoKind.Enumerable)
            return $"[{JsonShapeOf(info.ElementType!, depth)}, ...]";
        if (info.Kind != JsonTypeInfoKind.Object)
            return "<text>";

        return depth == 0
            ? "{...}"
            : $"{{{string.Join(", ", info.Properties.Where(property => property.Set is not null || property.AssociatedParameter is not null).Select(property => $"\"{property.Name}\": {JsonShapeOf(property.PropertyType, depth - 1)}"))}}}";
    }

    private static bool IsNumber(Type type) => type == typeof(long) || type == typeof(int) || type == typeof(decimal) || type == typeof(double);

    /// <summary>The text <paramref name="value" /> is, or names a file with.</summary>
    private static string Text(string value, TextReader input)
    {
        if (!value.StartsWith(FILE_MARK))
            return value;
        if (value == FROM_INPUT)
            return input.ReadToEnd();

        return value.Length > 1 && value[1] == FILE_MARK ? value[1..] : File.ReadAllText(value[1..]);
    }

    private JsonNode? ReadOne(string value, TextReader input)
    {
        if (_element == typeof(bool))
            return bool.TryParse(value, out bool isSet) ? isSet : throw new FormatException("Write true or false.");
        if (_element == typeof(long) || _element == typeof(int))
            return long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long whole) ? whole : throw new FormatException($"'{value}' is not a whole number.");
        if (IsNumber(_element))
            return decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal number) ? number : throw new FormatException($"'{value}' is not a number.");
        if (_element.IsEnum)
        {
            return Enum.GetNames(_element).FirstOrDefault(name => name.Equals(value, StringComparison.OrdinalIgnoreCase))
                   ?? throw new FormatException($"'{value}' is none of {string.Join(", ", Enum.GetNames(_element))}.");
        }

        if (_element == typeof(AgentFile) && !IsJson(value))
            return new JsonObject { ["name"] = Path.GetFileName(value), ["contentBase64"] = Convert.ToBase64String(File.ReadAllBytes(value)) };

        string text = Text(value, input);
        if (_element == typeof(AgentLink) && !IsJson(text))
            return new JsonObject { ["url"] = text };

        return IsObject(_element) ? JsonNode.Parse(text) : text;
    }

    private static bool IsJson(string value) => value.TrimStart().StartsWith('{');
}
