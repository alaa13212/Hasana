using System.Text.Json.Nodes;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>A user or a team that an Asana portfolio is shared with.</summary>
internal readonly record struct PortfolioShare(AsanaPerson Member, bool IsTeam, bool CanEdit)
{
    private const string TEAM_TYPE = "team";

    private const string ADMIN_ACCESS = "admin";

    private const string EDITOR_ACCESS = "editor";

    /// <summary>The share a membership of the portfolio gives; null when it names nobody.</summary>
    public static PortfolioShare? Of(JsonObject membership) => AsanaPerson.Of(membership["member"]) is { } member
        ? new PortfolioShare(member, membership["member"]!["resource_type"].AsText() == TEAM_TYPE, membership["access_level"].AsText() is ADMIN_ACCESS or EDITOR_ACCESS)
        : null;

    /// <summary>The share of the owner <paramref name="record" /> names, who edits the portfolio; null when it names none.</summary>
    public static PortfolioShare? OfOwner(JsonObject record) => AsanaPerson.Of(record["owner"]) is { } owner ? new PortfolioShare(owner, IsTeam: false, CanEdit: true) : null;

    /// <summary>The share of a user the portfolio's record lists as a member, which says nothing of what they may do.</summary>
    public static PortfolioShare? OfListed(JsonObject user) => AsanaPerson.Of(user) is { } member ? new PortfolioShare(member, IsTeam: false, CanEdit: false) : null;
}
