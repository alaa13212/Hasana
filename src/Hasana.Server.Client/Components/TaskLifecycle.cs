using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Components;

/// <summary>The way of a task from its start to its end, by the simple path or through a review.</summary>
public sealed record TaskLifecycle
{
    private const int REVIEW_STEP = 2;

    private WorkStatus Status { get; init; }

    private string? StatusName { get; init; }

    /// <summary>Whether the task has a team, whose Intake it waits or waited in.</summary>
    private bool HasTeam { get; init; }

    private bool IsInIntake { get; init; }

    private bool IsReviewed { get; init; }

    /// <summary>The steps in order: three on the simple path, four for a task that waits in an Intake, has a review or stands on the review path.</summary>
    public IReadOnlyList<LifecycleStep> Steps => IsInIntake || IsReviewed || Status.IsOnReviewPath() ? ReviewSteps() : SimpleSteps();

    /// <summary>The way of <paramref name="task" />, as its pane shows it.</summary>
    public static TaskLifecycle From(TaskDetail task) => new()
    {
        Status = task.Status,
        StatusName = task.StatusName,
        HasTeam = task.AssigneeTeam is not null || task.IsTriageAwaited(),
        IsInIntake = task.IsTriageAwaited() || (task is { AssigneeTeam: not null, Assignee: null, IsMilestone: false } && !task.Status.IsClosed()),
        IsReviewed = task.Review is not null,
    };

    /// <summary>The way of <paramref name="task" />, as a list shows it.</summary>
    public static TaskLifecycle From(TaskRow task) => new()
    {
        Status = task.Status,
        StatusName = task.StatusName,
        HasTeam = task.AssigneeTeamName is not null || task.IsInIntake,
        IsInIntake = task.IsInIntake,
        IsReviewed = task.IsReviewed,
    };

    private static IReadOnlyList<LifecycleStep> StepsOf(IReadOnlyList<WorkStatus> statuses, int current) =>
        statuses.Select((status, index) => new LifecycleStep(status, index < current ? LifecycleStand.Past : index == current ? LifecycleStand.Current : LifecycleStand.Ahead)).ToList();

    private IReadOnlyList<LifecycleStep> SimpleSteps()
    {
        WorkStatus[] statuses = [WorkStatus.ToDo, WorkStatus.InProgress, WorkStatus.Done];
        return StepsOf(statuses, Array.IndexOf(statuses, Status));
    }

    /// <summary>The steps through a review, whose third is named by what the review waits for or came to; a Rejected task is past none, as it may have been turned down at any of them.</summary>
    private IReadOnlyList<LifecycleStep> ReviewSteps()
    {
        bool isAtReview = Status.IsOnReviewPath() && !Status.IsClosed();
        WorkStatus[] statuses = [WorkStatus.ToDo, WorkStatus.InProgress, isAtReview ? Status : WorkStatus.InReview, Status.IsClosed() ? Status : WorkStatus.Approved];
        int current = isAtReview ? REVIEW_STEP : Array.IndexOf(statuses, Status);
        List<LifecycleStep> steps = StepsOf(statuses, current).ToList();
        if (Status == WorkStatus.Rejected)
            steps = steps.Select(step => step.Stand == LifecycleStand.Past ? step with { Stand = LifecycleStand.Ahead } : step).ToList();

        steps[0] = steps[0] with
        {
            IsIntake = HasTeam && (IsInIntake || Status != WorkStatus.ToDo),
            Stand = IsInIntake && steps[0].Stand == LifecycleStand.Past ? LifecycleStand.Ahead : steps[0].Stand,
        };
        if (Status.TypeNameShown(StatusName) is { } typeName)
            steps[REVIEW_STEP] = steps[REVIEW_STEP] with { TypeName = typeName };

        return steps;
    }
}
