using Hasana.Application.Refusals;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Adds tasks to projects.</summary>
internal interface INewTasks
{
    /// <summary>
    ///     Adds <paramref name="wanted" /> after the last task of its section, within the open change of its project, which saves it. Refuses with
    ///     <see cref="Refusal.UnknownSection" />.
    /// </summary>
    Task<TaskItem> AddAsync(NewTask wanted, CancellationToken cancellationToken);

    /// <summary>
    ///     Adds the subtask <paramref name="wanted" /> under its parent within the open change, which saves it, recording it in its own history alone.
    /// </summary>
    TaskItem AddSubtask(NewSubtask wanted);
}
