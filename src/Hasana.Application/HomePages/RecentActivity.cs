namespace Hasana.Application.HomePages;

/// <summary>What the Recent activity Widget shows: whether it is about any team, its latest lines, and whether there are older ones.</summary>
public sealed record RecentActivity(bool HasTeams, IReadOnlyList<RecentActivityItem> Items, bool HasMore)
{
    /// <summary>How many days back it tells of, today among them.</summary>
    public const int DAYS = 30;
}
