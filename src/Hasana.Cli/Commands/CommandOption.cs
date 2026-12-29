using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Hasana.Application.Agents.Tools;

namespace Hasana.Cli.Commands;

/// <summary>One option of a command: an argument of its tool, or a property of one.</summary>
internal sealed class CommandOption
{
    private readonly string _argument;
    private readonly string? _property;
    private readonly OptionValue _value;

    /// <summary>The name after the two hyphens, such as <c>due-date</c>.</summary>
    public string Name { get; }

    public bool IsRequired { get; }

    /// <summary>Whether it may be given without a value.</summary>
    public bool IsSwitch => _value.IsSwitch;

    /// <summary>Whether it may be given several times.</summary>
    public bool IsList => _value.IsList;

    /// <summary>What the option is for, empty when nothing says so.</summary>
    public string Description { get; }

    public string Usage => $"--{Name} {_value.Shape}{(IsList ? " (repeatable)" : string.Empty)}{(IsRequired ? " (required)" : string.Empty)}";

    private CommandOption(ParameterInfo argument, JsonPropertyInfo? property)
    {
        ICustomAttributeProvider? described = property is null ? argument : property.AttributeProvider;
        _argument = argument.Name!;
        _property = property?.Name;
        Description = described?.GetCustomAttributes(typeof(DescriptionAttribute), inherit: true).OfType<DescriptionAttribute>().FirstOrDefault()?.Description ?? string.Empty;
        _value = new OptionValue(property?.PropertyType ?? argument.ParameterType);
        Name = JsonNamingPolicy.KebabCaseLower.ConvertName(_property ?? _argument);
        IsRequired = described?.IsDefined(typeof(NeededAttribute), inherit: true) == true
                     || (property is null ? !argument.HasDefaultValue : property.IsRequired || property.AssociatedParameter is { HasDefaultValue: false, IsNullable: false });
    }

    public static CommandOption Of(ParameterInfo argument) => new(argument, null);

    public static CommandOption Of(ParameterInfo argument, JsonPropertyInfo property) => new(argument, property);

    /// <summary>The JSON of <paramref name="values" />.</summary>
    public JsonNode? Read(IReadOnlyList<string> values, TextReader input)
    {
        try
        {
            return _value.Read(values, input);
        }
        catch (Exception exception) when (exception is FormatException or JsonException or IOException or UnauthorizedAccessException)
        {
            throw new CliException($"--{Name}: {exception.Message}", CliException.MISUSED);
        }
    }

    /// <summary>Puts <paramref name="value" /> where the option belongs in <paramref name="arguments" />.</summary>
    public void Set(JsonObject arguments, JsonNode? value)
    {
        if (_property is null)
        {
            arguments[_argument] = value;
            return;
        }

        if (arguments[_argument] is not JsonObject holder)
            arguments[_argument] = holder = [];

        holder[_property] = value;
    }
}
