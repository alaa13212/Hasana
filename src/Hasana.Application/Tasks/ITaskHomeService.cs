using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Tasks;

[RemoteService]
public interface ITaskHomeService
{
    /// <summary>
    ///     Adds a task, but never a subtask, to a project after its section's last task; adding it again changes nothing. Whoever
    ///     reads the task and works on the project's team's projects may; refuses with <see cref="Refusal.UnknownTask" />,
    ///     <see cref="Refusal.UnknownProject" />, <see cref="Refusal.UnknownSection" /> or <see cref="Refusal.ProjectChangeNotAllowed" />.
    /// </summary>
    Task AddHomeAsync(AddHomeForm form, CancellationToken cancellationToken);

    /// <summary>Takes a task out of a project, under the same rule as <see cref="AddHomeAsync" />; its last project is refused with <see cref="Refusal.TaskNeedsAHome" />.</summary>
    Task RemoveHomeAsync(RemoveHomeForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Moves a task to a place in a section of a project it lives in, under the same rule as <see cref="AddHomeAsync" />; refuses
    ///     with <see cref="Refusal.TaskNotInProject" /> or <see cref="Refusal.NeighbourNotInSection" />.
    /// </summary>
    Task MoveTaskAsync(MoveTaskForm form, CancellationToken cancellationToken);
}
