using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A custom field of the workspace, with the options of a Dropdown in the order they are offered.</summary>
public sealed record CustomFieldSummary(long Id, string Name, CustomFieldKind Kind, IReadOnlyList<CustomFieldOptionSummary> Options);
