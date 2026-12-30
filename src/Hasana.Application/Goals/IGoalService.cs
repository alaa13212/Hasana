using Hasana.Application.Activity;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.RemoteService;

namespace Hasana.Application.Goals;

/// <summary>
///     Goals: a team's lead or a lead above makes one and whoever works on the team's projects changes it; workspace admins and the leads of teams with none above do both for Organisation goals.
///     A Private goal is unknown to all but workspace admins, whoever may change it, its owner and its Goal members. Every change but to its Goal members is kept in its activity, and an agent
///     makes none: it is refused with <see cref="Refusal.GoalChangeNotForAgents" />.
/// </summary>
[RemoteService]
public interface IGoalService
{
    /// <summary>
    ///     The goals of the Organisation or of one team with every goal under them that the caller reaches through goals they may read, whichever team it is of, or the caller's own goals: open
    ///     ones alone unless asked otherwise, narrowed by period, status and owner, with the sub-goals of those folded open that pass the same filters. A goal folded open that is not in the list lists none. Refuses with <see cref="Refusal.UnknownTeam" />.
    /// </summary>
    Task<GoalList> GetGoalsAsync(GoalsQuery query, CancellationToken cancellationToken);

    /// <summary>What making a goal needs, apart from the teams the caller leads.</summary>
    Task<GoalChoices> GetChoicesAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Makes a goal the caller owns and answers its id; refuses with <see cref="Refusal.UnknownTeam" />, with <see cref="Refusal.TeamRetired" />, with <see cref="Refusal.UnknownPerson" /> once the caller is deactivated, with <see cref="Refusal.GoalCreationNotAllowed" />
    ///     and with <see cref="Refusal.InvalidGoalPeriod" />. The people it is shared with become its Goal members and are told; refuses with <see cref="Refusal.UnknownPerson" /> for one who is not active.
    ///     One made under another goal is connected to it as <see cref="IGoalConnectionService.ConnectAsync" /> does, or not made at all when that refuses, and leaves out the deactivated of those it is shared with; the owner of a Private one becomes a Goal member of a Private one made under it, and is told, unless they may read it already.
    /// </summary>
    Task<long> CreateGoalAsync(NewGoalForm form, CancellationToken cancellationToken);

    /// <summary>A goal with its latest activity; refuses with <see cref="Refusal.UnknownGoal" />.</summary>
    Task<GoalDetail> GetGoalAsync(long goalId, CancellationToken cancellationToken);

    /// <summary>One page of a goal's Goal activity, newest first; refuses with <see cref="Refusal.UnknownGoal" />.</summary>
    Task<ActivityPage<GoalActivityView>> GetActivityAsync(ActivityQuery query, CancellationToken cancellationToken);

    /// <summary>What a description change changed, by the id its activity entry carries; refuses with <see cref="Refusal.UnknownDescriptionChange" />.</summary>
    Task<DescriptionDiff> GetDescriptionChangesAsync(long goalId, long revisionId, CancellationToken cancellationToken);

    /// <summary>Renames a goal; refuses with <see cref="Refusal.UnknownGoal" /> and with <see cref="Refusal.GoalChangeNotAllowed" />.</summary>
    Task RenameAsync(GoalNameForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Replaces a goal's description, whatever it says now, under the same rule as <see cref="RenameAsync" />. Whoever it newly mentions is told once the
    ///     caller leaves the text or some minutes after they last saved it.
    /// </summary>
    Task<SavedDescription> DescribeAsync(GoalDescriptionForm form, CancellationToken cancellationToken);

    /// <summary>Tells those the caller put into a goal's description and that it still mentions; nothing when there are none.</summary>
    Task LeaveDescriptionAsync(long goalId, CancellationToken cancellationToken);

    /// <summary>
    ///     Names the Goal owner, who is told unless they did it themselves, or clears it, under the same rule as <see cref="RenameAsync" />; refuses with
    ///     <see cref="Refusal.UnknownPerson" /> for a person who is not active and with <see cref="Refusal.GoalOwnerNotEligible" />.
    /// </summary>
    Task SetOwnerAsync(GoalOwnerForm form, CancellationToken cancellationToken);

    /// <summary>The people who may be named Goal owner, by name, under the same rule as <see cref="RenameAsync" />.</summary>
    Task<IReadOnlyList<PersonSummary>> GetOwnerCandidatesAsync(long goalId, CancellationToken cancellationToken);

    /// <summary>Changes the Goal period, under the same rule as <see cref="RenameAsync" />; refuses with <see cref="Refusal.InvalidGoalPeriod" />.</summary>
    Task SetPeriodAsync(GoalPeriodForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Changes the Status cadence, under the same rule as <see cref="RenameAsync" />; the period it is changed in owes no update. Refuses with
    ///     <see cref="Refusal.UnknownStatusCadence" />.
    /// </summary>
    Task SetCadenceAsync(GoalCadenceForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes a goal Public or Private, keeping its Goal members, under the same rule as <see cref="RenameAsync" />; refuses with <see cref="Refusal.UnknownVisibility" />.
    ///     Making it Public closes the open Access requests for it.
    /// </summary>
    Task SetVisibilityAsync(GoalVisibilityForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Adds a Goal member, who is told in Activity, unless they are one, under the same rule as <see cref="RenameAsync" />; refuses with <see cref="Refusal.UnknownPerson" />
    ///     for a person who is not active.
    /// </summary>
    Task AddMemberAsync(GoalMemberForm form, CancellationToken cancellationToken);

    /// <summary>Removes a Goal member, under the same rule as <see cref="RenameAsync" />; a person who is none changes nothing.</summary>
    Task RemoveMemberAsync(GoalMemberForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Deletes a goal with its Status updates, values, Goal members and connections, leaving its sub-goals and connected items, closes the open Access requests for it and
    ///     tells its owner unless they did it themselves: for a team's goal, its lead, a lead above or a workspace admin; for an Organisation goal, a workspace admin or a lead of a
    ///     team with none above. Refuses with <see cref="Refusal.UnknownGoal" /> and with <see cref="Refusal.GoalDeleteNotAllowed" />.
    /// </summary>
    Task DeleteAsync(long goalId, CancellationToken cancellationToken);
}
