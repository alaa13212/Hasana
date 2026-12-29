using Hasana.Application.Forms;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Shifting;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Moves tasks between people, teams and Intake, and reports who may be assigned.</summary>
internal interface ITaskHands
{
    /// <summary>Whether the caller may assign people to the tasks of <paramref name="teamId" />.</summary>
    Task<bool> MayAssignAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>Whether the caller may assign themselves to the tasks of <paramref name="teamId" />, as one of its people.</summary>
    Task<bool> MayAssignSelfAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>The ids of the teams <see cref="MayAssignAsync" /> says yes for.</summary>
    Task<IReadOnlySet<long>> ListAssigningTeamsAsync(CancellationToken cancellationToken);

    /// <summary>The ids of the teams <see cref="MayAssignSelfAsync" /> says yes for.</summary>
    Task<IReadOnlyList<long>> ListTeamsTakingCallerAsync(CancellationToken cancellationToken);

    /// <summary>The active people the caller may assign to the tasks of <paramref name="teamId" />, ordered by name; none when the caller may not assign.</summary>
    Task<IReadOnlyList<PersonSummary>> ListAssignableAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>The ids of those of the teams with <paramref name="teamIds" /> whose tasks the person with <paramref name="personId" /> may be given by whoever assigns there.</summary>
    Task<IReadOnlySet<long>> FindTeamsTakingAsync(long personId, IReadOnlyCollection<long> teamIds, CancellationToken cancellationToken);

    /// <summary>Every team with its active people who are not Guests, by name.</summary>
    Task<IReadOnlyList<TeamChoice>> ListDestinationsAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Every team, by name, with those of its people whom the caller may give each of <paramref name="given" /> at once, rather than only suggest them; none when they may not
    ///     assign one of the tasks.
    /// </summary>
    Task<IReadOnlyList<TeamChoice>> ListChoicesForAllAsync(IReadOnlyCollection<TaskItem> given, CancellationToken cancellationToken);

    /// <summary>The ids of those of <paramref name="given" /> that wait in an Intake and get a span, or a later Start date or Due date, when they are accepted with <paramref name="due" />, or with no Due date named when it is null.</summary>
    Task<long[]> FindPushedByAcceptingAsync(IReadOnlyCollection<TaskItem> given, DateOnly? due, CancellationToken cancellationToken);

    /// <summary>
    ///     The other people the caller last assigned tasks to and may assign to a task of <paramref name="teamId" />, most recent first, a handful at most;
    ///     only people of that team when <paramref name="isTeamOnly" />.
    /// </summary>
    Task<IReadOnlyList<RecentAssignee>> ListRecentAssigneesAsync(long teamId, bool isTeamOnly, CancellationToken cancellationToken);

    /// <summary>
    ///     Where assigning as <paramref name="form" /> asks places <paramref name="task" />: on the person, or in their team's Intake with them as its Suggested
    ///     assignee; refuses as assigning does, except for want of a Form.
    /// </summary>
    Task<AssignmentPlacement> PlaceAsync(TaskItem task, AssignTaskForm form, CancellationToken cancellationToken);

    /// <summary>Assigns the task as <paramref name="form" /> asks, optionally sharing <paramref name="sharedTicket" /> with a Date change made in the same move; refuses with a <see cref="FormRequiredException" /> a team that takes it from the Actor only through a Form.</summary>
    Task<AssignmentChangeResult> AssignAsync(AssignTaskForm form, DateChangeTicket? sharedTicket, CancellationToken cancellationToken);

    /// <summary>
    ///     Assigns a task of a Selection as <paramref name="form" /> asks, with no Undo; refuses with <see cref="Refusal.AssigneeOnlySuggested" /> a person it would only be
    ///     suggested for, and with <see cref="Refusal.FormRequiredOneByOne" /> a team that takes the task from the Actor only through a Form.
    /// </summary>
    Task AssignInSelectionAsync(AssignTaskForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Sends <paramref name="task" />, within the open change that holds it, to the Intake of the team <paramref name="form" /> names, with the person named, even one the
    ///     caller could assign, as its Suggested assignee. Refuses as assigning does, except for want of a Form.
    /// </summary>
    Task SendToIntakeAsync(TaskItem task, AssignTaskForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Where a new task of a project goes that <paramref name="wish" /> wants done by a person: to the person when the caller may assign them, else to their team's Intake
    ///     with them as Suggested assignee. When they are deactivated or no member of the team named with them, or of any when none is, it goes to that team's Intake, or to
    ///     that of the project's team, with nobody suggested.
    /// </summary>
    Task<AssignmentPlacement> PlaceNewAsync(AssigneeWish wish, CancellationToken cancellationToken);

    /// <summary>
    ///     The place of a new task of <paramref name="teamId" /> on the caller, by the rule of <see cref="MayAssignSelfAsync" />, within the open change; refuses as
    ///     assigning them there does.
    /// </summary>
    Task<AssignmentPlacement> PlaceNewOnCallerAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>
    ///     The place of a new task of <paramref name="teamId" /> that <paramref name="form" /> names a person or team for, within the open change; refuses as assigning it to
    ///     them does.
    /// </summary>
    Task<AssignmentPlacement> PlaceNewAsAskedAsync(long teamId, AssignTaskForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Finds where each of <paramref name="made" /> goes, asking <paramref name="places" /> once for each assignee, and dates it for that: another team is only asked for the Due date, unless the task is a Milestone, and a task that waits in Intake gets no Start date. Answers those that go
    ///     to someone, to be given with <see cref="GiveNewAsync" />.
    /// </summary>
    Task<IReadOnlyList<PlacedTask>> PlaceDatedAsync<TAssignee>(IEnumerable<DatedTask<TAssignee>> made, AssigneePlaces<TAssignee> places) where TAssignee : notnull;

    /// <summary>
    ///     Gives each of <paramref name="given" />, new, open and saved with nobody assigned or following, to where its placement says, in the same queries however many there are;
    ///     landing in Intake, as a Milestone given to a team does not, makes the caller, when a person, the Requester of one that has none. Nobody is told of a subtask whose parent is given to them too.
    /// </summary>
    Task GiveNewAsync(IReadOnlyCollection<PlacedTask> given, CancellationToken cancellationToken);

    /// <summary>Forwards the Intake item as <paramref name="form" /> asks, by the rules of <see cref="ChangeAsync" />, and answers what undoes it, nothing for an Actor that is no person.</summary>
    Task<AssignmentChangeResult> ForwardAsync(SendToTeamForm form, CancellationToken cancellationToken);

    /// <summary>Executes <paramref name="intention" />, checking rights, closed-task rules, Intake, Request chain, Followers, Activity history and Notices.</summary>
    Task ChangeAsync(TaskHandIntentionBase intention, CancellationToken cancellationToken);
}
