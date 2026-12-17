using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reviews;

/// <summary>What follows from a change to a task's reviews: its history, its Due date pause and the notices of both.</summary>
internal interface IReviewFollowUp
{
    /// <summary>Records <paramref name="transition" /> of <paramref name="task" /> and pauses or resumes its Due date and returns it along its Request chain, within the open change.</summary>
    Task ApplyAsync(TaskItem task, ReviewTransition transition, CancellationToken cancellationToken);

    /// <summary>Notes that the Due date of <paramref name="task" /> was changed by hand, from which an open pause counts.</summary>
    Task NoteDueDateChangedAsync(TaskItem task, CancellationToken cancellationToken);
}
