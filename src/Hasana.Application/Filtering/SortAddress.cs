using Hasana.Domain.Projects;

namespace Hasana.Application.Filtering;

/// <summary>Writes a page's sort order into its address and reads it back.</summary>
public static class SortAddress
{
    /// <summary>The query parameter a page's address keeps its sort order in.</summary>
    public const string QUERY = "sort";

    private const string DESCENDING = "-";

    /// <summary>The text of <paramref name="sort" />, led by a minus when <paramref name="isDescending" />.</summary>
    public static string Write(TaskSort sort, bool isDescending) => $"{(isDescending ? DESCENDING : string.Empty)}{sort}";

    /// <summary>The sort <paramref name="text" /> names; null for none and for text that is not a sort.</summary>
    public static (TaskSort Sort, bool IsDescending)? Read(string? text)
    {
        bool isDescending = text?.StartsWith(DESCENDING, StringComparison.Ordinal) == true;
        string name = isDescending ? text![DESCENDING.Length..] : text ?? string.Empty;
        return Enum.TryParse(name, out TaskSort sort) && Enum.IsDefined(sort) ? (sort, isDescending) : null;
    }
}
