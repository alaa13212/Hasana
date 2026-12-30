using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Repeats;

/// <summary>Makes the next copy of a task that repeats, within the open change.</summary>
internal interface IRepeatCopies
{
    /// <summary>Makes the next copy of <paramref name="task" />, which was just completed, and moves its Repeat to the copy; answers the copy, null when it does not repeat.</summary>
    Task<TaskItem?> MakeNextAsync(TaskItem task, CancellationToken cancellationToken);
}
