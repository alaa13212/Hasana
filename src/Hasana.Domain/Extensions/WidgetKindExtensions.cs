using Hasana.Domain.HomePages;

namespace Hasana.Domain.Extensions;

public static class WidgetKindExtensions
{
    /// <summary>Whether the Widget is about teams, which the person may tick.</summary>
    public static bool IsAboutTeams(this WidgetKind kind) => kind is WidgetKind.TeamNumbers or WidgetKind.Projects or WidgetKind.UpcomingDeadlines or WidgetKind.RecentActivity;

    /// <summary>Whether the Widget always has a whole row, whatever width is picked.</summary>
    public static bool IsAlwaysFullWidth(this WidgetKind kind) => kind is WidgetKind.ActivityGrid;
}
