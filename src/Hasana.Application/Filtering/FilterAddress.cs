using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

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
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { LeaveOutWhatIsGone } },
    };

    /// <summary>The text of <paramref name="filter" />; null for none or a filter of tasks with nothing in it.</summary>
    public static string? Write(FilterGroup? filter) =>
        filter is null || (filter.IsEmpty && filter.Of == FilterOf.Tasks) ? null : JsonSerializer.Serialize(filter, OPTIONS);

    /// <summary>The filter <paramref name="text" /> names; null for none, for text that is not a filter and for one <see cref="FilterRules.IsValid" /> turns down.</summary>
    public static FilterGroup? Read(string? text, bool canNameRoles = false)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        try
        {
            return JsonSerializer.Deserialize<FilterGroup>(text, OPTIONS) is { } filter && FilterRules.IsValid(filter, canNameRoles) ? filter : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Keeps <see cref="FilterCondition.IsUnavailable" /> and <see cref="FilterCondition.GoneOptions" /> out of an address: whoever reads the filter works out what is unavailable to them.</summary>
    private static void LeaveOutWhatIsGone(JsonTypeInfo info)
    {
        if (info.Type != typeof(FilterCondition))
            return;

        foreach (JsonPropertyInfo property in info.Properties.Where(property => property.Name is "isUnavailable" or "goneOptions").ToList())
            info.Properties.Remove(property);
    }
}
