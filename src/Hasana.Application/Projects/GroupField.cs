using Hasana.Application.Tasks;
using Hasana.Domain;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Projects;

/// <summary>The Dropdown field a project's tasks are grouped by, with its options in order.</summary>
public sealed record GroupField(long Id, string Name, IReadOnlyList<CustomFieldOptionSummary> Options) : INamed
{
    /// <summary>The field to group by that <paramref name="field" /> is, read with its options.</summary>
    public static GroupField From(CustomField field) => new(field.Id, field.Name, field.Options.OrderBy(option => option.Position).Select(CustomFieldOptionSummary.From).ToList());
}
