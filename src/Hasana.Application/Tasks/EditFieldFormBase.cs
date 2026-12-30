using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Tasks;

/// <summary>What changing a field asks, on a project or a portfolio: its name and, for a Dropdown, every option it has and any new ones, in the order to offer them.</summary>
public abstract class EditFieldFormBase
{
    public long FieldId { get; set; }

    [ValidDisplayName(Refusal.MissingFieldName)]
    public string Name { get; set; } = string.Empty;

    [LeftToService(Refusal.MissingFieldOptions)]
    [ValidDisplayNames(Refusal.MissingFieldOptionName)]
    [DistinctNames(Refusal.DuplicateFieldOption)]
    public IReadOnlyList<FieldOptionAnswer> Options { get; set; } = [];
}
