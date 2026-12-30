using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What creating a field asks, on a project or a portfolio: its name, its kind and, for a Dropdown, its options.</summary>
public abstract class NewFieldFormBase
{
    [ValidDisplayName(Refusal.MissingFieldName)]
    public string Name { get; set; } = string.Empty;

    [DefinedValue(Refusal.UnknownFieldKind)]
    public virtual CustomFieldKind Kind { get; set; } = CustomFieldKind.Text;

    [NotEmpty(Refusal.MissingFieldOptions, When = nameof(IsDropdown))]
    [ValidDisplayNames(Refusal.MissingFieldOptionName)]
    [DistinctNames(Refusal.DuplicateFieldOption)]
    public IReadOnlyList<string> OptionNames { get; set; } = [];

    /// <summary>Whether the field is a Dropdown, which alone has options.</summary>
    public bool IsDropdown => Kind == CustomFieldKind.Dropdown;
}
