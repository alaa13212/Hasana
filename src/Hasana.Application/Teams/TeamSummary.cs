using Hasana.Application.People;
using Hasana.Domain;
using Hasana.Domain.Teams;

namespace Hasana.Application.Teams;

/// <summary>A team, its place in the team tree and what the person asking may do to it, with how many people belong to it and who leads it, both without those deactivated, and whether it is retired.</summary>
/// <param name="ParentId">The id of the team it sits under; null at the top of the tree.</param>
/// <param name="Rights">What the person asking may do to the team.</param>
public sealed record TeamSummary(long Id, string Name, long? ParentId, TeamRights Rights, int MemberCount = 0, IReadOnlyList<PersonSummary>? Leads = null, bool IsRetired = false) : INamed
{
    public static TeamSummary From(Team team) => new(team.Id, team.Name, team.ParentId, TeamRights.NONE, IsRetired: team.IsRetired);

    /// <summary>A team as <paramref name="form" /> makes it, before the server answers.</summary>
    public static TeamSummary From(NewTeamForm form, long id) => new(id, form.Name, form.ParentId, TeamRights.NONE);

    /// <summary>The team retired, or taking work again.</summary>
    public TeamSummary Retired(bool isRetired) => this with { IsRetired = isRetired };

    /// <summary>The summary of <paramref name="team" /> with what <paramref name="readout" /> read beside it.</summary>
    public static TeamSummary From(Team team, TeamReadout readout) =>
        new(team.Id, team.Name, team.ParentId, readout.Rights, readout.Memberships.Count,
            readout.Memberships.Where(membership => membership.Role == TeamRole.Lead).Select(membership => PersonSummary.From(membership.Person))
                .OrderBy(person => person.Name, StringComparer.CurrentCultureIgnoreCase).ToList(), team.IsRetired);

    /// <summary>The team renamed to <paramref name="name" />.</summary>
    public TeamSummary Renamed(string name) => this with { Name = name };

    /// <summary>The team under another parent; null for the top of the tree.</summary>
    public TeamSummary Under(long? parentId) => this with { ParentId = parentId };

    public TeamNode ToNode() => new(Id, ParentId);
}
