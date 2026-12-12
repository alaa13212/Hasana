using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What creating a custom field asks: the project, the field's name, its kind and, for a Dropdown, its options.</summary>
public sealed class NewCustomFieldForm
{
    public long ProjectId { get; set; }

    [ValidDisplayName(Refusal.MissingFieldName)]
    public string Name { get; set; } = string.Empty;

    [DefinedValue(Refusal.UnknownFieldKind)]
    public CustomFieldKind Kind { get; set; } = CustomFieldKind.Text;

    [ValidDisplayNames(Refusal.InvalidFieldOptions)]
    [DistinctNames(Refusal.InvalidFieldOptions)]
    public IReadOnlyList<string> OptionNames { get; set; } = [];
}
