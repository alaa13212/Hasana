using Hasana.Domain.Extensions;

namespace Hasana.Domain.HomePages;

/// <summary>A Widget on a person's Home page, at full or half width.</summary>
/// <param name="TeamIds">The ids of the teams ticked for a Widget about teams; null while it follows the person's own.</param>
public sealed record WidgetPlace(WidgetKind Kind, bool IsFullWidth = false, IReadOnlyList<long>? TeamIds = null)
{
    /// <summary>How many rows a list in a Widget with a whole row shows at first.</summary>
    public const int ROWS_WIDE = 10;

    /// <summary>Whether the Widget has a whole row, as one that is always at full width does whatever is asked.</summary>
    public bool IsFullWidth { get; init => field = value || Kind.IsAlwaysFullWidth(); } = IsFullWidth || Kind.IsAlwaysFullWidth();

    /// <summary>Whether it is a Widget about teams with none ticked.</summary>
    internal bool HasNoneTicked => Kind.IsAboutTeams() && TeamIds is null;

    /// <summary>With the teams of <paramref name="teamIds" /> ticked beside those ticked already.</summary>
    public WidgetPlace Ticked(IEnumerable<long> teamIds) => WithTeams((TeamIds ?? []).Union(teamIds));

    /// <summary>With the team <paramref name="teamId" /> no longer ticked.</summary>
    public WidgetPlace Unticked(long teamId) => WithTeams((TeamIds ?? []).Where(id => id != teamId));

    /// <summary>With no team ticked, following the person's own.</summary>
    public WidgetPlace FollowingOwnTeams() => WithTeams([]);

    private WidgetPlace WithTeams(IEnumerable<long> teamIds) => this with { TeamIds = teamIds.ToList() is { Count: > 0 } ticked ? ticked : null };
}
