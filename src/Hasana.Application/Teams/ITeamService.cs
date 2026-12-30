using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Teams;

[RemoteService]
public interface ITeamService
{
    /// <summary>Every team in the workspace with what the caller may do to each.</summary>
    Task<TeamList> GetTeamsAsync(CancellationToken cancellationToken);

    /// <summary>The people who belong to a team, without those deactivated, strongest role first; refuses with <see cref="Refusal.UnknownTeam" />.</summary>
    Task<IReadOnlyList<TeamMember>> GetMembersAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>The people who belong to each team, without those deactivated; a team without any is left out.</summary>
    Task<IReadOnlyList<TeamRoster>> GetRostersAsync(CancellationToken cancellationToken);

    /// <summary>Every active person in the workspace, ordered by name, to pick from when adding someone to a team.</summary>
    Task<IReadOnlyList<PersonSummary>> GetPeopleAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Creates a team and answers its id. A workspace admin creates one anywhere; a lead of the parent or a team
    ///     above creates a sub-team; anyone else is refused with <see cref="Refusal.TeamCreationNotAllowed" />.
    /// </summary>
    Task<long> CreateTeamAsync(NewTeamForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Renames a team. A workspace admin or a lead of the team or a team above may; anyone else is refused with
    ///     <see cref="Refusal.TeamRenameNotAllowed" />.
    /// </summary>
    Task RenameTeamAsync(TeamNameForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Places a team, with everything below it, under another parent or at the top of the tree; workspace admins
    ///     only, and never under itself or a team below it (<see cref="Refusal.TeamBelowItself" />).
    /// </summary>
    Task MoveTeamAsync(MoveTeamForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Adds a person to a team with a role, or sets the role of one already in it. A workspace admin or a lead of
    ///     the team or a team above may; anyone else is refused with <see cref="Refusal.MembershipChangeNotAllowed" />. Someone deactivated can be given
    ///     another role but not be added (<see cref="Refusal.UnknownPerson" />).
    /// </summary>
    Task SetMemberAsync(MembershipForm form, CancellationToken cancellationToken);

    /// <summary>Removes a person from a team, under the same rule as <see cref="SetMemberAsync" />; their open tasks there stay assigned, to be reassigned.</summary>
    Task RemoveMemberAsync(long teamId, long personId, CancellationToken cancellationToken);

    /// <summary>
    ///     How many open tasks need reassignment once a person leaves a team, private ones included; none for someone who is not in it. For those who may change who belongs to
    ///     the team, as <see cref="SetMemberAsync" /> says.
    /// </summary>
    Task<int> CountTasksLeftByAsync(long teamId, long personId, CancellationToken cancellationToken);

    /// <summary>The team's current policies and policy change list; refuses with <see cref="Refusal.UnknownTeam" />.</summary>
    Task<TeamPolicies> GetPoliciesAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>
    ///     Applies <paramref name="form" /> and lists each policy it changes in the team's policy change list; only the
    ///     team's lead or a lead above may (<see cref="Refusal.TeamPolicyChangeNotAllowed" />). Someone deactivated who is not in
    ///     the team cannot be made Dispatcher (<see cref="Refusal.UnknownPerson" />).
    /// </summary>
    Task ChangePoliciesAsync(TeamPoliciesForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Adds a Review type to a team, or changes one of its own, and lists it in the team's policy change list; only the team's lead or
    ///     a lead above may (<see cref="Refusal.TeamPolicyChangeNotAllowed" />).
    /// </summary>
    Task SaveReviewTypeAsync(ReviewTypeForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Adds a deliverable kind to a team, or renames, limits, re-icons, turns on or turns off one of its own; only the team's lead or a
    ///     lead above may (<see cref="Refusal.TeamPolicyChangeNotAllowed" />). It lists nothing in the policy change list and tells nobody.
    /// </summary>
    Task SaveDeliverableKindAsync(DeliverableKindForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes a team follow the team above again in one of its own built-in deliverable kinds, or Hasana's own default where no team
    ///     above saved the kind, under the same rule. Deliverables already of the kind stay as they are; a kind that follows already is left alone.
    /// </summary>
    Task FollowUpperDeliverableKindAsync(long teamId, long kindId, CancellationToken cancellationToken);

    /// <summary>Removes a Review type of a team, under the same rule; reviews asked with it stay as they are.</summary>
    Task RemoveReviewTypeAsync(long teamId, long reviewTypeId, CancellationToken cancellationToken);
}
