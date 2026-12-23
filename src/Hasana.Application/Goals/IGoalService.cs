using Hasana.Application.Activity;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Goals;

/// <summary>
///     Goals: a team's lead or a lead above makes one for the team and whoever works on the team's projects changes it; workspace admins and the leads of teams with
///     none above make and change Organisation goals. Everyone signed in reads them. Every change is kept in the goal's activity, and an agent makes none:
///     it is refused with <see cref="Refusal.GoalChangeNotForAgents" />.
/// </summary>
[RemoteService]
public interface IGoalService
{
    /// <summary>The goals of the Organisation, of one team or of the caller, the period that ends first leading, then by name; refuses with <see cref="Refusal.UnknownTeam" />.</summary>
    Task<IReadOnlyList<GoalSummary>> GetGoalsAsync(GoalsQuery query, CancellationToken cancellationToken);

    /// <summary>What making a goal needs, apart from the teams the caller leads.</summary>
    Task<GoalChoices> GetChoicesAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Makes a goal the caller owns and answers its id; refuses with <see cref="Refusal.UnknownTeam" />, with <see cref="Refusal.UnknownPerson" /> once the caller is deactivated, with <see cref="Refusal.GoalCreationNotAllowed" />
    ///     and with <see cref="Refusal.InvalidGoalPeriod" />.
    /// </summary>
    Task<long> CreateGoalAsync(NewGoalForm form, CancellationToken cancellationToken);

    /// <summary>A goal with its latest activity; refuses with <see cref="Refusal.UnknownGoal" />.</summary>
    Task<GoalDetail> GetGoalAsync(long goalId, CancellationToken cancellationToken);

    /// <summary>Everything in a goal's activity, newest first; refuses with <see cref="Refusal.UnknownGoal" />.</summary>
    Task<IReadOnlyList<GoalActivityView>> GetActivityAsync(long goalId, CancellationToken cancellationToken);

    /// <summary>What a description change changed, by the id its activity entry carries; refuses with <see cref="Refusal.UnknownDescriptionChange" />.</summary>
    Task<DescriptionDiff> GetDescriptionChangesAsync(long goalId, long revisionId, CancellationToken cancellationToken);

    /// <summary>The HTML <paramref name="markdown" /> would show as in a goal's description.</summary>
    Task<string> PreviewDescriptionAsync(string markdown, CancellationToken cancellationToken);

    /// <summary>Renames a goal; refuses with <see cref="Refusal.UnknownGoal" /> and with <see cref="Refusal.GoalChangeNotAllowed" />.</summary>
    Task RenameAsync(GoalNameForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Replaces a goal's description and tells the people newly mentioned in it, under the same rule as <see cref="RenameAsync" />; refuses with
    ///     <see cref="Refusal.DescriptionChanged" /> when it is no longer the one the caller saw.
    /// </summary>
    Task DescribeAsync(GoalDescriptionForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Names the Goal owner, who is told unless they did it themselves, or clears it, under the same rule as <see cref="RenameAsync" />; refuses with
    ///     <see cref="Refusal.UnknownPerson" /> for a person who is not active and with <see cref="Refusal.GoalOwnerNotEligible" />.
    /// </summary>
    Task SetOwnerAsync(GoalOwnerForm form, CancellationToken cancellationToken);

    /// <summary>The people who may be named Goal owner, by name, under the same rule as <see cref="RenameAsync" />.</summary>
    Task<IReadOnlyList<PersonSummary>> GetOwnerCandidatesAsync(long goalId, CancellationToken cancellationToken);

    /// <summary>Changes the Goal period, under the same rule as <see cref="RenameAsync" />; refuses with <see cref="Refusal.InvalidGoalPeriod" />.</summary>
    Task SetPeriodAsync(GoalPeriodForm form, CancellationToken cancellationToken);
}
