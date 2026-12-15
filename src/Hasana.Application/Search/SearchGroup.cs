namespace Hasana.Application.Search;

/// <summary>The results of one kind that the searcher may open, the best first, and how many there are in all.</summary>
public sealed record SearchGroup<T>(IReadOnlyList<T> Items, int Total)
{
    /// <summary>A group with no results.</summary>
    public static SearchGroup<T> Empty { get; } = new([], 0);
}
