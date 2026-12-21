using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Tasks;

[RemoteService]
public interface ITaskHomeService
{
    /// <summary>
    ///     Adds a task to a project after its section's last task, unless it lives there already, itself or through a task above it.
    ///     Whoever reads the task and works on the project's team's projects may; refuses with <see cref="Refusal.UnknownTask" />,
    ///     <see cref="Refusal.UnknownProject" />, <see cref="Refusal.UnknownSection" /> or <see cref="Refusal.ProjectChangeNotAllowed" />.
    /// </summary>
    Task AddHomeAsync(AddHomeForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Takes a task out of a project it was added to, under the same rule as <see cref="AddHomeAsync" />; refuses with
    ///     <see cref="Refusal.TaskNotInProject" />, <see cref="Refusal.TaskNeedsAHome" /> for the last one of a task that is no subtask, or
    ///     <see cref="Refusal.MilestoneNeedsDeliveryProject" /> when a Backlog would come to own a Milestone.
    /// </summary>
    Task RemoveHomeAsync(RemoveHomeForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Moves a task to a place in a section of a project it lives in, under the same rule as <see cref="AddHomeAsync" />; refuses
    ///     with <see cref="Refusal.TaskNotInProject" /> or <see cref="Refusal.NeighbourNotInSection" />.
    /// </summary>
    Task MoveTaskAsync(MoveTaskForm form, CancellationToken cancellationToken);
}
