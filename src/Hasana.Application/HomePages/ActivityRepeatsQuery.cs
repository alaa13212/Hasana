namespace Hasana.Application.HomePages;

/// <summary>Which line of repeats to open, by the latest thing folded into it.</summary>
public sealed class ActivityRepeatsQuery : WidgetTeamsQuery
{
    public RecentActivityKind Kind { get; set; }

    /// <summary>The <see cref="RecentActivityItem.EntryId" /> of the line.</summary>
    public long EntryId { get; set; }
}
