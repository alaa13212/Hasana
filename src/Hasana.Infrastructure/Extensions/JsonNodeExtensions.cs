using System.Globalization;
using System.Text.Json.Nodes;
using Hasana.Domain.Calendar;
using Hasana.Domain.People;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Readers of the JSON records Asana gives, which read what is not there or not of the kind as null.</summary>
internal static class JsonNodeExtensions
{
    private const string DAY_FORMAT = "yyyy-MM-dd";

    private const string DAY_AND_TIME_FORMAT = "yyyy-MM-dd HH:mm";

    /// <summary>The text of <paramref name="node" />; null when it is no text.</summary>
    public static string? AsText(this JsonNode? node) => (node as JsonValue)?.GetValue<string>();

    /// <summary>The text of <paramref name="node" /> as a name: without control characters, trimmed and cut to <paramref name="maxLength" />; empty when it is no text.</summary>
    public static string AsName(this JsonNode? node, int maxLength) => node.AsText().AsPlainName(maxLength);

    /// <summary>The flag of <paramref name="node" />; null when it is no flag.</summary>
    public static bool? AsFlag(this JsonNode? node) => (node as JsonValue)?.GetValue<bool>();

    /// <summary>The number of <paramref name="node" />; null when it is no number.</summary>
    public static decimal? AsNumber(this JsonNode? node) => node is JsonValue value && value.TryGetValue(out decimal number) ? number : null;

    /// <summary>The moment <paramref name="node" /> writes; null when it writes none.</summary>
    public static DateTimeOffset? AsMoment(this JsonNode? node) => DateTimeOffset.TryParse(node.AsText(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset moment) ? moment : null;

    /// <summary>The day <paramref name="node" /> writes; null when it writes none.</summary>
    public static DateOnly? AsDay(this JsonNode? node) => DateOnly.TryParseExact(node.AsText(), DAY_FORMAT, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly day) ? day : null;

    /// <summary>The text of a custom field's <paramref name="value" />, a date as its day, or as its day and time in the time zone of <paramref name="calendar" /> when it has a time; null for no value.</summary>
    public static string? FieldTextIn(this JsonObject value, WorkingCalendar calendar)
    {
        JsonNode? date = value["date_value"];
        if (date?["date_time"].AsMoment() is { } moment)
            return calendar.LocalTimeOf(moment).ToString(DAY_AND_TIME_FORMAT, CultureInfo.InvariantCulture);

        return date?["date"].AsDay()?.ToString(DAY_FORMAT, CultureInfo.InvariantCulture) ?? value["display_value"].AsText();
    }

    /// <summary>The records of <paramref name="node" />, none when it is no list.</summary>
    public static IEnumerable<JsonObject> RecordsOf(this JsonNode? node) => (node as JsonArray)?.OfType<JsonObject>() ?? [];

    /// <summary>The <c>gid</c> of an Asana <paramref name="record" />.</summary>
    public static string? GidOf(this JsonNode? record) => record?["gid"].AsText();

    /// <summary>The normalised email of an Asana <paramref name="user" />; null when it has none or one too long to keep.</summary>
    public static string? EmailOf(this JsonObject user)
    {
        string? email = user["email"].AsText();
        return string.IsNullOrWhiteSpace(email) || EmailAddress.Normalise(email).Length > EmailAddress.MAX_LENGTH ? null : EmailAddress.Normalise(email);
    }
}
