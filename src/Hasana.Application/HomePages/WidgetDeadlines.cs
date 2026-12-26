namespace Hasana.Application.HomePages;

/// <summary>
///     What the Upcoming deadlines Widget shows: whether it is about any team, the first deadlines or all of them when asked for, how many the reader may read in all, how many are
///     left out as private, and how many are past, private ones too.
/// </summary>
public sealed record WidgetDeadlines(bool HasTeams, IReadOnlyList<WidgetDeadline> Items, int TotalCount, int PrivateCount, int LateCount)
{
    /// <summary>How many days after today are listed.</summary>
    public const int DAYS_AHEAD = 14;
}
