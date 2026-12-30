using System.Text.Json.Nodes;
using Hasana.Domain.Calendar;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>A field made for a project or a portfolio: its id and kind, and the ids of its options by their Asana ids and by their names in lower case.</summary>
internal sealed record FieldMap(long Id, CustomFieldKind Kind, IReadOnlyDictionary<string, long> OptionsByGid, IReadOnlyDictionary<string, long> OptionsByName)
{
    /// <summary>What <paramref name="value" />, which Asana holds for the field, answers it with, times being those of <paramref name="calendar" />.</summary>
    public FieldAnswer AnswerOf(JsonObject value, WorkingCalendar calendar) => Kind switch
    {
        CustomFieldKind.Number => default(FieldAnswer) with { Number = value["number_value"].AsNumber() },
        CustomFieldKind.Date => default(FieldAnswer) with { Date = DayOf(value["date_value"], calendar) },
        CustomFieldKind.Duration => default(FieldAnswer) with { Seconds = SecondsOf(value) },
        CustomFieldKind.Dropdown => default(FieldAnswer) with { OptionId = OptionOf(value["enum_value"] as JsonObject) },
        _ => default(FieldAnswer) with { Text = (value["text_value"].AsText() ?? value.FieldTextIn(calendar) ?? string.Empty).Trim().CutTo(CustomField.MAX_TEXT_LENGTH).NullIfBlank() },
    };

    /// <summary>Whether <paramref name="value" />, which Asana holds for the field, is a duration that a Duration field cannot hold.</summary>
    public bool IsLost(JsonObject value) => Kind == CustomFieldKind.Duration && value["number_value"] is not null && SecondsOf(value) is null;

    private static int? SecondsOf(JsonObject value) => value["number_value"].AsNumber() is { } minutes ? Duration.OfMinutes(minutes) : null;

    private static DateOnly? DayOf(JsonNode? date, WorkingCalendar calendar) => date?["date_time"].AsMoment() is { } moment ? calendar.DayOf(moment) : date?["date"].AsDay();

    private long? OptionOf(JsonObject? chosen)
    {
        if (chosen is null)
            return null;

        if (chosen.GidOf() is { } gid && OptionsByGid.TryGetValue(gid, out long byGid))
            return byGid;

        return chosen["name"].AsText() is { } name && OptionsByName.TryGetValue(name.Trim().ToLowerInvariant(), out long byName) ? byName : null;
    }
}
