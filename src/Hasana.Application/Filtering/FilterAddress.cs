using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hasana.Application.Filtering;

/// <summary>Writes a filter into a page's address and reads it back.</summary>
public static class FilterAddress
{
    /// <summary>The query parameter a page's address keeps its filter in.</summary>
    public const string QUERY = "filter";

    private static readonly JsonSerializerOptions OPTIONS = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>The text of <paramref name="filter" />; null for none or one with nothing in it.</summary>
    public static string? Write(FilterGroup? filter) =>
        filter is null || (filter.Conditions.Count == 0 && filter.Groups.Count == 0) ? null : JsonSerializer.Serialize(filter, OPTIONS);

    /// <summary>The filter <paramref name="text" /> names; null for none, for text that is not a filter and for one that cannot be run.</summary>
    public static FilterGroup? Read(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        try
        {
            return JsonSerializer.Deserialize<FilterGroup>(text, OPTIONS) is { } filter && FilterRules.IsValid(filter) ? filter : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
