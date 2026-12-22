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
        _ => ViewLayout.List,
    };

    /// <summary>The <see cref="ProjectLink.VIEW_QUERY" /> value for <paramref name="layout" />; null for the List, which has none.</summary>
    public static string? Write(ViewLayout layout) => layout switch
    {
        ViewLayout.Board => ProjectLink.BOARD_VIEW,
        ViewLayout.Overview => ProjectLink.OVERVIEW_VIEW,
        ViewLayout.Timeline => ProjectLink.TIMELINE_VIEW,
        _ => null,
    };
}
