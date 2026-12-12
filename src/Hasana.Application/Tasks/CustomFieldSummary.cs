using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A custom field of a project, with the options of a Dropdown in the order they are offered and whether it is on the project's list.</summary>
public sealed record CustomFieldSummary(long Id, string Name, CustomFieldKind Kind, IReadOnlyList<CustomFieldOptionSummary> Options, bool IsListed = true);
