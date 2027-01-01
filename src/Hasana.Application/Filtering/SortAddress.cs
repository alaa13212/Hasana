using System.Globalization;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;

namespace Hasana.Application.Filtering;

/// <summary>Writes a page's sort order into its address and reads it back.</summary>
public static class SortAddress
{
    /// <summary>The query parameter a page's address keeps its sort order in.</summary>
    public const string QUERY = "sort";

    private const string DESCENDING = "-";

    /// <summary>The text of <paramref name="ordering" />: the sort, or the id of its field, led by a minus when it is reversed.</summary>
    public static string Write(TaskOrdering ordering) => Write(ordering.FieldId?.ToInvariantString() ?? ordering.By.ToString(), ordering.IsDescending);

    /// <summary>The text of a sort by <paramref name="name" />, led by a minus when it is reversed.</summary>
    public static string Write(string name, bool isDescending) => $"{(isDescending ? DESCENDING : string.Empty)}{name}";

    /// <summary>The order <paramref name="text" /> names; null for none and for text that is not a sort.</summary>
    public static TaskOrdering? Read(string? text)
    {
        (string name, bool isDescending) = Split(text);
        if (long.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out long fieldId))
            return TaskOrdering.ByField(fieldId, isDescending);

        return EnumParser.ReadDefined<TaskSort>(name) is { } sort and not TaskSort.Field ? new TaskOrdering(sort, isDescending) : null;
    }

    /// <summary>The name of what <paramref name="text" /> sorts by, empty for none, and whether it is reversed.</summary>
    public static (string Name, bool IsDescending) Split(string? text) =>
        text?.StartsWith(DESCENDING, StringComparison.Ordinal) == true ? (text[DESCENDING.Length..], true) : (text ?? string.Empty, false);
}
