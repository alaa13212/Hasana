using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A custom field of a project, with the options of a Dropdown in the order they are offered and whether it is on the project's list.</summary>
public sealed record CustomFieldSummary(long Id, string Name, CustomFieldKind Kind, IReadOnlyList<CustomFieldOptionSummary> Options, bool IsListed = true) : IFieldSummary
{
    /// <summary>The summary once the field is on the project's list, or off it.</summary>
    public CustomFieldSummary Listed(bool isListed) => this with { IsListed = isListed };

    /// <summary>The summary of <paramref name="field" />, which needs its options loaded in order.</summary>
    public static CustomFieldSummary From(CustomField field) => new(field.Id, field.Name, field.Kind, field.Options.Select(CustomFieldOptionSummary.From).ToList(), !field.IsOffList);
}
