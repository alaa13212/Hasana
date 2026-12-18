using Hasana.Domain.Tasks;

namespace Hasana.Application.Filtering;

/// <summary>A Custom field a condition can name, with the names of a Dropdown's options.</summary>
public sealed record FilterCustomField(string Name, CustomFieldKind Kind, IReadOnlyList<string> Options);
