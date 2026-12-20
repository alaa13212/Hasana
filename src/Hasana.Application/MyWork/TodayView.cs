using Hasana.Domain.Tasks;

namespace Hasana.Application.MyWork;

/// <summary>What a person should see to today.</summary>
public sealed record TodayView(IReadOnlyList<TodayTask> Tasks, IReadOnlyList<TodayAnswer> Answers, IReadOnlyList<TodayIntakeItem> Intake, IReadOnlyList<TodayStatusUpdate> StatusUpdates)
{
    /// <summary>The tasks <paramref name="due" /> by today with what <paramref name="readout" /> read beside them.</summary>
    public static TodayView From(IEnumerable<TaskItem> due, TodayReadout readout) =>
        new(due.Select(task => TodayTask.From(task, readout.Today)).ToList(), readout.Answers, readout.Intake, readout.StatusUpdates);
}
