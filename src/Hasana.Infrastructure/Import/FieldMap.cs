using System.Text.Json.Nodes;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>A field made for a project or a portfolio: its id and kind, and the ids of its options by their Asana ids and by their names in lower case.</summary>
internal sealed record FieldMap(long Id, CustomFieldKind Kind, IReadOnlyDictionary<string, long> OptionsByGid, IReadOnlyDictionary<string, long> OptionsByName)
{
    /// <summary>The values that <paramref name="record" />, a task, project or portfolio, carries for <paramref name="fields" />, which are by their Asana ids; each with the id of its field.</summary>
    public static IEnumerable<(long FieldId, FieldAnswer Answer)> AnswersIn(JsonObject record, IReadOnlyDictionary<string, FieldMap> fields)
    {
        foreach (JsonObject value in record["custom_fields"].RecordsOf())
        {
            if (value.GidOf() is { } gid && fields.TryGetValue(gid, out FieldMap? field) && field.AnswerOf(value) is { IsEmpty: false } answer)
                yield return (field.Id, answer);
        }
    }

    private FieldAnswer AnswerOf(JsonObject value) => Kind switch
    {
        CustomFieldKind.Number => new FieldAnswer(null, value["number_value"].AsNumber(), null),
        CustomFieldKind.Dropdown => new FieldAnswer(null, null, OptionOf(value["enum_value"] as JsonObject)),
        _ => new FieldAnswer((value["text_value"].AsText() ?? value["display_value"].AsText() ?? string.Empty).Trim().CutTo(CustomField.MAX_TEXT_LENGTH).NullIfBlank(), null, null),
    };

    private long? OptionOf(JsonObject? chosen)
    {
        if (chosen is null)
            return null;

        if (chosen.GidOf() is { } gid && OptionsByGid.TryGetValue(gid, out long byGid))
            return byGid;

        return chosen["name"].AsText() is { } name && OptionsByName.TryGetValue(name.Trim().ToLowerInvariant(), out long byName) ? byName : null;
    }
}
