using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Reads the Work review a task has.</summary>
internal interface ITaskReviews
{
    /// <summary>The task's review with its deliverables, their reviewers, rounds and verdicts, tracked; null when it has none.</summary>
    Task<WorkReview?> FindAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>The review of <paramref name="task" /> as its pane shows it to the caller, who may change the task when <paramref name="canChange" />; null when it has none.</summary>
    Task<WorkReviewView?> ReadAsync(TaskItem task, bool canChange, CancellationToken cancellationToken);
}
