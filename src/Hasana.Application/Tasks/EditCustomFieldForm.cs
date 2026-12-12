using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Tasks;

/// <summary>What changing a custom field asks: its name and, for a Dropdown, every option it has and any new ones, in the order to offer them.</summary>
public sealed class EditCustomFieldForm
{
    public long FieldId { get; set; }

    [ValidDisplayName(Refusal.MissingFieldName)]
    public string Name { get; set; } = string.Empty;

    [ValidDisplayNames(Refusal.InvalidFieldOptions)]
    [DistinctNames(Refusal.InvalidFieldOptions)]
    public IReadOnlyList<FieldOptionAnswer> Options { get; set; } = [];
}
