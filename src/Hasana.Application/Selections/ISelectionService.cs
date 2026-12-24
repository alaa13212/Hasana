using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Selections;

/// <summary>Changes every task of a Selection or, when any refuses, none, with a <see cref="SelectionRefusedException" />; a task that already has the value is left as it is.</summary>
/// <remarks>A task named twice counts once; more than <see cref="SelectionLimits.MAX_TASKS" /> refuse with <see cref="Refusal.TooManySelected" />.</remarks>
[RemoteService]
public interface ISelectionService
{
    /// <summary>What the caller may do to the tasks, which tasks stop the rest, and the tags they can be given.</summary>
    Task<SelectionStanding> GetStandingAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken);

    /// <summary>
    ///     Sets the tasks to To do, In progress or Done, as each is by hand and with no offer to undo it; a review waited on and any open Decision request stop Done.
    ///     An Approved task counts as Done.
    /// </summary>
    Task SetStatusAsync(SelectionStatusForm form, CancellationToken cancellationToken);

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
}
