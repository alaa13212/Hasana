using System.Text.Json.Nodes;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>A user or a team that an Asana portfolio or goal is shared with.</summary>
internal readonly record struct AsanaShare(AsanaPerson Member, bool IsTeam, bool CanEdit)
{
    private const string TEAM_TYPE = "team";

    private const string ADMIN_ACCESS = "admin";

    private const string EDITOR_ACCESS = "editor";

    /// <summary>The share a membership of the portfolio or goal gives; null when it names neither a user nor a team, such as an Asana AI teammate.</summary>
    public static AsanaShare? Of(JsonObject membership) => AsanaPerson.Of(membership["member"]) is { } member && membership["member"]!["resource_type"].AsText() is AsanaPerson.USER_TYPE or TEAM_TYPE
        ? new AsanaShare(member, membership["member"]!["resource_type"].AsText() == TEAM_TYPE, membership["access_level"].AsText() is ADMIN_ACCESS or EDITOR_ACCESS)
        : null;

    /// <summary>The share of the owner <paramref name="record" /> names, who edits the portfolio or goal; null when it names no user.</summary>
    public static AsanaShare? OfOwner(JsonObject record) => AsanaPerson.OfUser(record["owner"]) is { } owner ? new AsanaShare(owner, IsTeam: false, CanEdit: true) : null;

    /// <summary>The share of a user the record of the portfolio or goal lists beside its owner, which says nothing of what they may do; null when it names no user.</summary>
    public static AsanaShare? OfListed(JsonObject user) => AsanaPerson.OfUser(user) is { } member ? new AsanaShare(member, IsTeam: false, CanEdit: false) : null;
}
