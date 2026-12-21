using System.Globalization;
using Hasana.Application.Extensions;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>A custom field of a task and its value, with a Dropdown's options.</summary>
public sealed record AgentFieldValue(long FieldId, string Name, CustomFieldKind Kind, string? Value, IReadOnlyList<AgentNamed> Options)
{
    /// <summary>The field as <paramref name="view" /> shows it; the value of a Dropdown is its option's name.</summary>
    public static AgentFieldValue From(TaskFieldView view) => new(view.FieldId, view.Name, view.Kind, view.ReadAs(view, CultureInfo.InvariantCulture), view.Options.Select(option => new AgentNamed(option.Id, option.Name)).ToList());
}
