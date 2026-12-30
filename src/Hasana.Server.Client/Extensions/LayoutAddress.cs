using System.Globalization;
using Hasana.Application.Projects;
using Hasana.Application.Views;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Domain.Views;

namespace Hasana.Server.Client.Extensions;

/// <summary>How a page's address writes the layout it shows and which tasks it shows by their completion.</summary>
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

    /// <summary>The <see cref="ProjectLink.VIEW_QUERY" /> value for <paramref name="layout" />; null for the List, which an address shows without one.</summary>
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

    /// <summary>The completion filter the address's <see cref="ProjectLink.SHOW_QUERY" /> value picks; null for none or an unknown one.</summary>
    public static TaskFilter? ReadShow(string? text) => Enum.TryParse(text, out TaskFilter filter) && Enum.IsDefined(filter) ? filter : null;

    /// <summary>The <see cref="ProjectLink.SHOW_QUERY" /> value for <paramref name="filter" />; null for none picked.</summary>
    public static string? WriteShow(TaskFilter? filter) => filter?.ToString();

    /// <summary>The days back the address's <see cref="ProjectLink.WINDOW_QUERY" /> value holds; null for none or no number above zero.</summary>
    public static int? ReadWindow(string? text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int days) && days > 0 ? days : null;

    /// <summary>The day the address's <see cref="ProjectLink.SINCE_QUERY" /> value holds; null for none or no ISO date.</summary>
    public static DateOnly? ReadSince(string? text) => text.TryParseIsoDate(out DateOnly since) ? since : null;

    /// <summary>The query parameters that show the tasks <paramref name="settings" /> let through by their completion, grouped as they say, a null one taking its parameter out.</summary>
    public static Dictionary<string, object?> WriteCompletion(SavedViewSettings settings) => new()
    {
        [ProjectLink.SHOW_QUERY] = WriteShow(settings.CompletionFilter),
        [ProjectLink.WINDOW_QUERY] = settings.WindowDays?.ToInvariantString(),
        [ProjectLink.SINCE_QUERY] = settings.Since?.ToIsoDate(),
        [ProjectLink.GROUP_QUERY] = settings.IsDoneGrouped ? ProjectLink.DONE_GROUP : null,
    };
}
