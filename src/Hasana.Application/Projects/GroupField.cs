using Hasana.Application.Tasks;
using Hasana.Domain;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Projects;

/// <summary>The Dropdown, Date or Duration field a project's tasks are grouped by, with the options of a Dropdown in order.</summary>
public sealed record GroupField(long Id, string Name, CustomFieldKind Kind, IReadOnlyList<CustomFieldOptionSummary> Options) : INamed
{
    /// <summary>The field to group by that <paramref name="field" /> is, read with its options.</summary>
    public static GroupField From(CustomField field) => new(field.Id, field.Name, field.Kind, field.Options.OrderBy(option => option.Position).Select(CustomFieldOptionSummary.From).ToList());
}
