using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Teams;

/// <summary>
///     Deletes and retires teams, and brings retired ones back. Every call refuses anyone but a workspace admin with <see cref="Refusal.NotWorkspaceAdmin" />, and a team there is not with
///     <see cref="Refusal.UnknownTeam" />; each change is recorded in the organisation's change list.
/// </summary>
[RemoteService]
public interface ITeamRemovalService
{
    /// <summary>What is in the way of <paramref name="removal" />, and what elsewhere names the team.</summary>
    Task<TeamRemovalCheck> CheckAsync(long teamId, TeamRemoval removal, CancellationToken cancellationToken);

    /// <summary>
    ///     Deletes the team for good with its members' places in it, policies, Intake Rules, Named views and group mappings; Task templates and Forms that assign to it assign to nobody
    ///     from then on, and whoever hands over an Expected deliverable of a Task template that the team was to approve names somebody. Refuses with a <see cref="TeamRemovalRefusedException" /> of <see cref="Refusal.TeamNotEmpty" /> while it has anything else.
    /// </summary>
    Task DeleteAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>
    ///     Retires the team, which takes no more work. Refuses with a <see cref="TeamRemovalRefusedException" /> of <see cref="Refusal.TeamHasOpenWork" /> while anything in it is open; one
    ///     retired already stays as it is.
    /// </summary>
    Task RetireAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>
    ///     Has a retired team take work again. Refuses with <see cref="Refusal.ParentTeamRetired" /> while the team above it is retired; one in use stays as it is.
    /// </summary>
    Task BringBackAsync(long teamId, CancellationToken cancellationToken);
}
