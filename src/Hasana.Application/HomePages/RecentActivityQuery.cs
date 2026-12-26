namespace Hasana.Application.HomePages;

/// <summary>Which teams' latest activity to list, and how many lines of it.</summary>
public sealed class RecentActivityQuery : WidgetTeamsQuery
{
    /// <summary>How many lines a list starts with, and how many more each asking adds.</summary>
    public const int PAGE = 10;

    /// <summary>The most lines to list.</summary>
    public int Count { get; set; } = PAGE;
}
