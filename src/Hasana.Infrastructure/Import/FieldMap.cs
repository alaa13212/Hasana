using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Import;

/// <summary>A custom field made for a project: its id and kind, and the ids of its options by their Asana ids and by their names in lower case.</summary>
internal sealed record FieldMap(long Id, CustomFieldKind Kind, IReadOnlyDictionary<string, long> OptionsByGid, IReadOnlyDictionary<string, long> OptionsByName);
