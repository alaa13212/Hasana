using Hasana.Application.People;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Shifting;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Moves tasks between people, teams and Intake, and reports who may be assigned.</summary>
internal interface ITaskHands
{
    /// <summary>Whether the caller may assign people to the tasks of <paramref name="teamId" />.</summary>
    Task<bool> MayAssignAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>The ids of the teams <see cref="MayAssignAsync" /> says yes for.</summary>
    Task<IReadOnlySet<long>> ListAssigningTeamsAsync(CancellationToken cancellationToken);

    /// <summary>The active people the caller may assign to the tasks of <paramref name="teamId" />, ordered by name; none when the caller may not assign.</summary>
    Task<IReadOnlyList<PersonSummary>> ListAssignableAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>Every team with its active people who are not Guests, by name.</summary>
    Task<IReadOnlyList<TeamChoice>> ListDestinationsAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     The other people the caller last assigned tasks to and may assign to a task of <paramref name="teamId" />, most recent first, a handful at most;
    ///     only people of that team when <paramref name="isTeamOnly" />.
    /// </summary>
    Task<IReadOnlyList<RecentAssignee>> ListRecentAssigneesAsync(long teamId, bool isTeamOnly, CancellationToken cancellationToken);

    /// <summary>
    ///     Where assigning as <paramref name="form" /> asks places <paramref name="task" />: on the person, or in their team's Intake with them as its Suggested
    ///     assignee; refuses as assigning does.
    /// </summary>
    Task<AssignmentPlacement> PlaceAsync(TaskItem task, AssignTaskForm form, CancellationToken cancellationToken);

    /// <summary>Assigns the task as <paramref name="form" /> asks, optionally sharing <paramref name="sharedTicket" /> with a Date change made in the same move.</summary>
    Task<AssignmentChangeResult> AssignAsync(AssignTaskForm form, DateChangeTicket? sharedTicket, CancellationToken cancellationToken);

    /// <summary>Lands <paramref name="task" />, new, open and saved with nobody assigned, in the Intake of the team with <paramref name="teamId" />, the caller its Requester.</summary>
    Task LandAsync(TaskItem task, long teamId, CancellationToken cancellationToken);

    /// <summary>Executes <paramref name="intention" />, checking rights, closed-task rules, Intake, Request chain, Followers, Activity history and Notices.</summary>
    Task ChangeAsync(TaskHandIntentionBase intention, CancellationToken cancellationToken);
}
