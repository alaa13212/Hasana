using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Goals;

/// <summary>
///     The Status updates of goals, which also close them. Whoever may read a goal reads them; whoever may change it, and an Organisation goal's owner, posts, edits and deletes
///     them. They tell nobody but those they newly mention. An agent changes none of it: it is refused with <see cref="Refusal.GoalChangeNotForAgents" />.
/// </summary>
[RemoteService]
public interface IGoalStatusUpdateService
{
    /// <summary>A goal's Status updates; refuses with <see cref="Refusal.UnknownGoal" />.</summary>
    Task<GoalStatusUpdateList> GetStatusUpdatesAsync(long goalId, CancellationToken cancellationToken);

    /// <summary>One Status update in full; refuses with <see cref="Refusal.UnknownStatusUpdate" />.</summary>
    Task<GoalStatusUpdateView> GetStatusUpdateAsync(long statusUpdateId, CancellationToken cancellationToken);

    /// <summary>
    ///     Posts an update of an open goal with one of its open statuses and returns its id, setting the current value first when the form holds one and keeping how far the goal
    ///     then is. Refuses with <see cref="Refusal.UnknownGoal" />, <see cref="Refusal.GoalStatusUpdateNotAllowed" />, <see cref="Refusal.GoalClosed" />,
    ///     <see cref="Refusal.GoalStatusNotOpen" /> and, for a value, <see cref="Refusal.GoalMeasureChanged" /> as <see cref="IGoalProgressService.SetValueAsync" /> does.
    /// </summary>
    Task<long> PostAsync(NewGoalStatusUpdateForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Changes what an update says, marking it Edited; the one that closed the goal changes its result, or reopens it when given an open status. Refuses with
    ///     <see cref="Refusal.UnknownStatusUpdate" />, <see cref="Refusal.GoalStatusUpdateNotAllowed" />, <see cref="Refusal.StatusUpdateChanged" /> when it no longer says what the
    ///     caller saw, and <see cref="Refusal.GoalStatusNotOpen" /> when an update with an open status is given a closing one.
    /// </summary>
    Task EditAsync(GoalStatusUpdateEditForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Deletes an update for good, reopening the goal it closed as <see cref="ReopenAsync" /> does; refuses with <see cref="Refusal.UnknownStatusUpdate" /> and
    ///     <see cref="Refusal.GoalStatusUpdateNotAllowed" />.
    /// </summary>
    Task DeleteAsync(long statusUpdateId, CancellationToken cancellationToken);

    /// <summary>
    ///     Closes an open goal by posting an update that holds the result and how far the goal is, which then stands still, and tells the Goal owner. Only whoever may change the goal
    ///     closes it. Refuses with <see cref="Refusal.UnknownGoal" />, <see cref="Refusal.GoalChangeNotAllowed" />, <see cref="Refusal.GoalClosed" /> and
    ///     <see cref="Refusal.GoalStatusNotClosing" />.
    /// </summary>
    Task CloseAsync(GoalClosingForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Opens a closed goal again with its last open status, or none, and tells the Goal owner; one that is open stays as it is. Only whoever may change the goal reopens it. Refuses
    ///     with <see cref="Refusal.UnknownGoal" /> and <see cref="Refusal.GoalChangeNotAllowed" />.
    /// </summary>
    Task ReopenAsync(long goalId, CancellationToken cancellationToken);
}
