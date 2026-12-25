using Hasana.Domain.HomePages;

namespace Hasana.Domain.Extensions;

public static class WidgetKindExtensions
{
    /// <summary>Whether the Widget is about teams, which the person may tick.</summary>
    public static bool IsAboutTeams(this WidgetKind kind) => kind is WidgetKind.TeamNumbers;
}
