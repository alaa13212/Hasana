using Hasana.Domain.Activity;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Reports;

/// <summary>A completed task with the entries of its Activity history that Cycle time is worked out from, oldest first, and its Due date pauses.</summary>
public sealed record TaskCourse(CompletedTask Task, IReadOnlyList<TaskStep> Steps, IReadOnlyList<PausedTime> Pauses)
{
    /// <summary>The entries of the parent task's Activity history, oldest first; empty for a task with none.</summary>
    public IReadOnlyList<TaskStep> ParentSteps { get; init; } = [];

    /// <summary>Whether the task counts beside its parent: when completed, someone had it who did not have the parent, or nobody had the parent.</summary>
    public bool IsOwnWork => AssigneeIn(ParentSteps) is not { } parentAssigneeId || (AssigneeIn(Steps) is { } assigneeId && assigneeId != parentAssigneeId);

    /// <summary>The task's Cycle time and Intake wait in <paramref name="calendar" />; null for one never given to a person, or imported with an assignee.</summary>
    public CycleTime? Measure(WorkingCalendar calendar)
    {
        if (Steps.Any(step => step is { IsImport: true, PersonId: not null }))
            return null;

        List<TaskStretch> stretches = Stretches();
        if (StartIn(stretches, calendar) is not { } start)
            return null;

        TimeSpan whole = TimeSpan.Zero;
        TimeSpan review = TimeSpan.Zero;
        TimeSpan intake = TimeSpan.Zero;
        foreach (TaskStretch stretch in stretches)
        {
            if (stretch.Standing.IsInIntake)
                intake += calendar.TimeOnWorkingDays(stretch.From, stretch.To);

            if (!stretch.Standing.IsCounted)
                continue;

            DateTimeOffset from = Later(stretch.From, start);
            whole += calendar.TimeOnWorkingDays(from, stretch.To);
            foreach (PausedTime pause in Pauses)
                review += calendar.TimeOnWorkingDays(Later(from, pause.From), pause.To is { } resumed && resumed < stretch.To ? resumed : stretch.To);
        }

        return new CycleTime(Task.CompletedAt, whole - review, review, intake);
    }

    /// <summary>Who <paramref name="steps" /> say a task was with when this one was completed; an import tells it of any time before.</summary>
    private long? AssigneeIn(IReadOnlyList<TaskStep> steps) =>
        steps.Where(step => step.IsPlacing && (step.IsImport || step.At <= Task.CompletedAt)).Select(step => step.PersonId).LastOrDefault();

    /// <summary>The time from the task's creation to its completion, cut at each entry.</summary>
    private List<TaskStretch> Stretches()
    {
        List<TaskStretch> stretches = new();
        TaskStanding standing = TaskStanding.Before(Steps);
        DateTimeOffset from = Task.CreatedAt;
        foreach (TaskStep step in Steps.TakeWhile(step => step.At <= Task.CompletedAt))
        {
            DateTimeOffset to = Later(from, step.At);
            stretches.Add(new TaskStretch(from, to, standing));
            standing = standing.After(step);
            from = to;
        }

        stretches.Add(new TaskStretch(from, Later(from, Task.CompletedAt), standing));
        return stretches;
    }

    /// <summary>
    ///     When Cycle time starts: when the task was first given to a person, or on the later Start date it had when next completed, or at In progress when
    ///     that came first; null for a task never given to a person. A Start date the task was completed before counts for nothing.
    /// </summary>
    private DateTimeOffset? StartIn(List<TaskStretch> stretches, WorkingCalendar calendar)
    {
        int first = stretches.FindIndex(stretch => stretch.Standing.HasAssignee);
        if (first < 0)
            return null;

        DateTimeOffset given = stretches[first].From;
        List<TaskStretch> since = stretches.Skip(first).ToList();
        DateTimeOffset completed = since.Where(stretch => stretch.Standing.Status.IsClosed()).Select(stretch => (DateTimeOffset?)stretch.From).FirstOrDefault() ?? Task.CompletedAt;
        if (StartDateAt(completed) is not { } startDate || calendar.StartOf(startDate) is var planned && (planned <= given || planned >= completed))
            return given;

        DateTimeOffset? begun = since.Where(stretch => stretch.Standing.Status == WorkStatus.InProgress).Select(stretch => (DateTimeOffset?)stretch.From).FirstOrDefault();
        return begun < planned ? begun : planned;
    }

    /// <summary>The Start date the task had at <paramref name="moment" />.</summary>
    private DateOnly? StartDateAt(DateTimeOffset moment)
    {
        foreach (TaskStep step in Steps.Where(step => step.Kind == ActivityKind.StartDateChanged && step.At > moment))
            return step.From is { } before ? before.ParseIsoDate() : null;

        return Task.StartDate;
    }

    private static DateTimeOffset Later(DateTimeOffset one, DateTimeOffset other) => one > other ? one : other;
}
