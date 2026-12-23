using Hasana.Application.Projects;
using Hasana.Domain.Views;

namespace Hasana.Server.Client.Extensions;

/// <summary>How a page's address writes the layout it shows.</summary>
public static class LayoutAddress
{
    /// <summary>The layout the address's <see cref="ProjectLink.VIEW_QUERY" /> value names: the List for none or an unknown one.</summary>
    public static ViewLayout Read(string? text) => text switch
    {
        ProjectLink.BOARD_VIEW => ViewLayout.Board,
        ProjectLink.OVERVIEW_VIEW => ViewLayout.Overview,
        ProjectLink.TIMELINE_VIEW => ViewLayout.Timeline,
        ProjectLink.CALENDAR_VIEW => ViewLayout.Calendar,
        _ => ViewLayout.List,
    };

    /// <summary>The <see cref="ProjectLink.VIEW_QUERY" /> value for <paramref name="layout" />; null for the List, which has none.</summary>
    public static string? Write(ViewLayout layout) => layout switch
    {
        ViewLayout.Board => ProjectLink.BOARD_VIEW,
        ViewLayout.Overview => ProjectLink.OVERVIEW_VIEW,
        ViewLayout.Timeline => ProjectLink.TIMELINE_VIEW,
        ViewLayout.Calendar => ProjectLink.CALENDAR_VIEW,
        _ => null,
    };

    /// <summary>What the address's <see cref="ProjectLink.SPAN_QUERY" /> value has a Calendar view show at a time: a month for none or an unknown one.</summary>
    public static CalendarSpan ReadSpan(string? text) => text == ProjectLink.WEEK_SPAN ? CalendarSpan.Week : CalendarSpan.Month;

    /// <summary>The <see cref="ProjectLink.SPAN_QUERY" /> value for <paramref name="span" />; null for a month, which has none.</summary>
    public static string? WriteSpan(CalendarSpan? span) => span == CalendarSpan.Week ? ProjectLink.WEEK_SPAN : null;
}
