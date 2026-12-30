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

    [ValidDisplayNames(Refusal.InvalidFieldOptions)]
    [DistinctNames(Refusal.InvalidFieldOptions)]
    public IReadOnlyList<string> OptionNames { get; set; } = [];
}
