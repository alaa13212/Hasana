namespace Hasana.Domain.HomePages;

/// <summary>Which Widget of the Home page; stored by its number.</summary>
public enum WidgetKind
{
    TodayStrip,

    UpNext,

    WaitingOnOthers,

    Drafts,

    MyNumbers,

    TeamNumbers,

    PrivateNotes,

    Projects,

    UpcomingDeadlines,

    /// <summary>The organisation's Activity grid, under the name Finished work.</summary>
    ActivityGrid,

    RecentActivity,
}
