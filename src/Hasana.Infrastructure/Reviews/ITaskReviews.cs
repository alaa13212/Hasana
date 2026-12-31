using Hasana.Application.Decisions;
using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Reads the Work review and the Decision requests a task has.</summary>
internal interface ITaskReviews
{
    /// <summary>The task's review with its deliverables, their reviewers, rounds and verdicts, tracked; null when it has none.</summary>
    Task<WorkReview?> FindAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>The review and the Decision requests of <paramref name="task" />, which needs its project loaded, with their rounds, and its Expected deliverables, tracked.</summary>
    Task<TaskReviewState> FindStateAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>As <see cref="FindStateAsync" /> for each of <paramref name="tasks" />, by task id, without the hand-off an approval returns along, in the same queries however many there are.</summary>
    Task<IReadOnlyDictionary<long, TaskReviewState>> FindStatesAsync(IReadOnlyCollection<TaskItem> tasks, CancellationToken cancellationToken);

    /// <summary>As <see cref="FindStatesAsync" />, untracked.</summary>
    Task<IReadOnlyDictionary<long, TaskReviewState>> ReadStatesAsync(IReadOnlyCollection<TaskItem> tasks, CancellationToken cancellationToken);

    /// <summary>The Decision requests of <paramref name="task" /> as its pane shows them to the caller, the first asked first.</summary>
    Task<IReadOnlyList<DecisionRequestView>> ReadDecisionsAsync(TaskItem task, bool canChange, CancellationToken cancellationToken);

    /// <summary>The review of <paramref name="task" /> as its pane shows it to the caller, who may change the task when <paramref name="canChange" />; null when it has none.</summary>
    Task<WorkReviewView?> ReadAsync(TaskItem task, bool canChange, CancellationToken cancellationToken);
}
