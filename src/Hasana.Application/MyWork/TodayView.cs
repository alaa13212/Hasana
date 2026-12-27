using Hasana.Domain.Tasks;

namespace Hasana.Application.MyWork;

/// <summary>What a person should see to today.</summary>
public sealed record TodayView(IReadOnlyList<TodayTask> Tasks, IReadOnlyList<TodayAnswer> Answers, IReadOnlyList<TodayIntakeItem> Intake, IReadOnlyList<TodayStatusUpdate> StatusUpdates)
{
    /// <summary>The tasks <paramref name="due" /> by today with what <paramref name="readout" /> read beside them.</summary>
    public static TodayView From(IEnumerable<TaskItem> due, TodayReadout readout) =>
        new(due.Select(task => TodayTask.From(task, readout.Today)).ToList(), readout.Answers, readout.Intake, readout.StatusUpdates);

    /// <summary>The same without anything of the task with <paramref name="taskId" />.</summary>
    public TodayView Without(long taskId) =>
        new(Tasks.Where(task => task.TaskId != taskId).ToList(), Answers.Where(answer => answer.OnTask.TaskId != taskId).ToList(), Intake.Where(item => item.TaskId != taskId).ToList(), StatusUpdates);

    /// <summary>The same without the answers of <paramref name="kinds" /> owed on the task with <paramref name="taskId" />.</summary>
    public TodayView Settling(long taskId, IReadOnlyList<OwedKind> kinds) =>
        this with { Answers = Answers.Where(answer => answer.OnTask.TaskId != taskId || !kinds.Contains(answer.OnTask.Owed.Kind)).ToList() };
}
