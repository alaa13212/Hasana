namespace Hasana.Domain.HomePages;

/// <summary>A Widget on a person's Home page, at full or half width.</summary>
/// <param name="TeamIds">The ids of the teams ticked for a Widget about teams; null while it follows the person's own.</param>
public sealed record WidgetPlace(WidgetKind Kind, bool IsFullWidth = false, IReadOnlyList<long>? TeamIds = null)
{
    /// <summary>With the teams that <paramref name="teamIds" /> ticks; the person's own for null.</summary>
    public WidgetPlace WithTeams(IReadOnlyList<long>? teamIds) => this with { TeamIds = teamIds };
}
