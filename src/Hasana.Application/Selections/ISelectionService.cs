using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.RemoteService;

namespace Hasana.Application.Selections;

/// <summary>Changes every task of a Selection or, when any refuses, none, with a <see cref="SelectionRefusedException" />; a task that already has the value is left as it is.</summary>
/// <remarks>A task named twice counts once; more than <see cref="SelectionLimits.MAX_COUNT" /> refuse with <see cref="Refusal.TooManySelected" />.</remarks>
[RemoteService]
public interface ISelectionService
{
    /// <summary>What the caller may do to the tasks, which tasks stop the rest, and the tags they can be given.</summary>
    Task<SelectionStanding> GetStandingAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken);

    /// <summary>
    ///     Sets the tasks to To do, In progress or Done, as each is by hand; a review waited on and any open Decision request stop Done. An Approved task
    ///     counts as Done. Answers the tokens that undo it, but none for a task that then has a next copy.
    /// </summary>
    Task<SelectionStatusResult> SetStatusAsync(SelectionStatusForm form, CancellationToken cancellationToken);

    /// <summary>Puts a tag on the tasks; one with no project that lists it refuses with <see cref="Refusal.TagNotOffered" />.</summary>
    Task AddTagAsync(SelectionTagForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Takes a tag off the tasks the caller sees it on; refuses with <see cref="Refusal.UnknownTag" /> when no project of the tasks that the caller may read lists it.
    /// </summary>
    Task RemoveTagAsync(SelectionTagForm form, CancellationToken cancellationToken);

    /// <summary>Makes the caller a follower of the tasks; one they read only by following a task below it refuses with <see cref="Refusal.FollowingNotAllowed" />.</summary>
    Task FollowAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken);

    /// <summary>Stops the caller following the tasks.</summary>
    Task StopFollowingAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken);

    /// <summary>Deletes the tasks with their subtasks at any depth; one below another of them goes with it and needs no right of its own.</summary>
    Task DeleteAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken);

    /// <summary>
    ///     Every team, by name, with those of its people whom <see cref="AssignAsync" /> can give all the tasks; none when the caller may not assign one of them.
    /// </summary>
    Task<IReadOnlyList<TeamChoice>> GetAssigneesAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken);

    /// <summary>
    ///     Assigns the tasks to a person, a team or, each in its own team, nobody, as when each is assigned alone and with no offer to undo it. A task the person could only be suggested for
    ///     refuses with <see cref="Refusal.AssigneeOnlySuggested" />, one that a team takes from the caller only through a Form with <see cref="Refusal.FormRequiredOneByOne" />, and one given
    ///     to a person out of an Intake with no Due date named, by an agent or when it has neither date, with <see cref="Refusal.IntakeAssignmentNeedsDueDate" />.
    /// </summary>
    Task AssignAsync(SelectionAssignmentForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Gives every task exactly the dates asked for, shifting the dependents that are no part of the Selection as their projects say, all under one token that
    ///     <see cref="ITaskUndoService" /> undoes. Refuses each task as <see cref="ITaskDateService.ChangeDatesAsync" /> does.
    /// </summary>
    Task<SelectionDatesResult> ChangeDatesAsync(SelectionDatesForm form, CancellationToken cancellationToken);

    /// <summary>Gives every task the Requested date, or clears it.</summary>
    Task SetRequestedDateAsync(SelectionRequestedDateForm form, CancellationToken cancellationToken);

    /// <summary>Gives every task the value of a Custom field; a task in no project with the field refuses with <see cref="Refusal.FieldNotOnTask" />.</summary>
    Task SetFieldValueAsync(SelectionFieldForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Moves the tasks to a section of a project, keeping their order; one in the project only through a task above it refuses with
    ///     <see cref="Refusal.InheritsProject" />.
    /// </summary>
    Task MoveAsync(SelectionMoveForm form, CancellationToken cancellationToken);

    /// <summary>Moves the tasks to a section of the caller's own My Tasks, keeping their order; one that is not there refuses with <see cref="Refusal.NotOnMyTasks" />.</summary>
    Task MoveMyTasksAsync(SelectionMyTasksMoveForm form, CancellationToken cancellationToken);

    /// <summary>Adds the tasks to a project, after its section's last task and in their order; one below another of them, or below a task of the project, is in it through that one and is left as it is.</summary>
    Task AddToProjectAsync(SelectionHomeForm form, CancellationToken cancellationToken);

    /// <summary>Takes the tasks out of a project; refuses each as <see cref="ITaskHomeService.RemoveHomeAsync" /> does, or with <see cref="Refusal.InheritsProject" />.</summary>
    Task RemoveFromProjectAsync(SelectionProjectForm form, CancellationToken cancellationToken);

    /// <summary>Moves Intake items the caller triages to another team's Intake.</summary>
    Task ForwardAsync(SelectionTeamForm form, CancellationToken cancellationToken);

    /// <summary>Assigns Intake items to the caller, whose teams allow claiming, all with the same Due date when one is named; an agent's call that names none refuses each with <see cref="Refusal.IntakeAssignmentNeedsDueDate" />.</summary>
    Task ClaimAsync(SelectionClaimForm form, CancellationToken cancellationToken);

    /// <summary>Declines Intake items the caller triages and answers the tokens that undo it, but none for a task that then has a next copy.</summary>
    Task<SelectionStatusResult> DeclineAsync(SelectionDeclineForm form, CancellationToken cancellationToken);

    /// <summary>Returns tasks assigned to the caller to the Intake of the team each is in.</summary>
    Task ReturnToIntakeAsync(SelectionReturnForm form, CancellationToken cancellationToken);

    /// <summary>Hands tasks assigned to the caller off to another team.</summary>
    Task HandOffAsync(SelectionTeamForm form, CancellationToken cancellationToken);
}
