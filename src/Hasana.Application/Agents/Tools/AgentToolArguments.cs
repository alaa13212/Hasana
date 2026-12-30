using System.Reflection;
using System.Text.Json.Serialization.Metadata;

namespace Hasana.Application.Agents.Tools;

/// <summary>What an <see cref="AgentTool" /> takes of its arguments and of the parts of those that are objects.</summary>
public static class AgentToolArguments
{
    /// <summary>Whether a call must give <paramref name="argument" />.</summary>
    public static bool IsRequired(ParameterInfo argument) => !argument.HasDefaultValue || IsNeeded(argument);

    /// <summary>Whether a call must give <paramref name="part" /> with the object it is part of.</summary>
    public static bool IsRequired(JsonPropertyInfo part) =>
        part.IsRequired || part.AssociatedParameter is { HasDefaultValue: false, IsNullable: false } || (part.AttributeProvider is { } attributes && IsNeeded(attributes));

    /// <summary>Whether a call can give <paramref name="part" />.</summary>
    public static bool IsTaken(JsonPropertyInfo part) => part.Set is not null || part.AssociatedParameter is not null;

    private static bool IsNeeded(ICustomAttributeProvider attributes) => attributes.IsDefined(typeof(NeededAttribute), inherit: true);
}
