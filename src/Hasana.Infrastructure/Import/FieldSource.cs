using System.Text.Json.Nodes;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Import;

/// <summary>A project or a portfolio as Asana gives it, whose custom fields are to be made.</summary>
/// <param name="Definitions">What the fields are by their Asana ids, the list itself defining one that is missing.</param>
/// <param name="Kinds">The kinds of field that can be made.</param>
internal readonly record struct FieldSource(JsonObject Record, IReadOnlyDictionary<string, JsonObject> Definitions, IReadOnlyCollection<CustomFieldKind> Kinds);
