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

    /// <summary>The id of the person who had the task when it was last completed; null for nobody.</summary>
    public long? AssigneeId => AssigneeIn(Steps);

    /// <summary>Whether the task counts beside its parent: when completed, someone had it who did not have the parent, or nobody had the parent.</summary>
    public bool IsOwnWork => AssigneeIn(ParentSteps) is not { } parentAssigneeId || (AssigneeId is { } assigneeId && assigneeId != parentAssigneeId);

    /// <summary>
    ///     The task's Cycle time and Intake wait in <paramref name="calendar" />, only the parts in which it was with one of the teams with
    ///     <paramref name="teamIds" /> unless those are null; null for a task never given to a person, or imported with an assignee.
    /// </summary>
    public CycleTime? Measure(WorkingCalendar calendar, IReadOnlyCollection<long>? teamIds = null)
    {
        if (Steps.Any(step => step is { IsImport: true, PersonId: not null }))
            return null;

        List<TaskStretch> stretches = Stretches();
        if (StartIn(stretches, calendar) is not { } start)
            return null;

        TimeSpan whole = TimeSpan.Zero;
        TimeSpan review = TimeSpan.Zero;
        TimeSpan intake = TimeSpan.Zero;
        bool isIntakeOnly = teamIds is not null;
        foreach (TaskStretch stretch in stretches.Where(stretch => teamIds is null || IsWithAny(stretch, teamIds)))
        {
            if (stretch.Standing.IsInIntake)
                intake += calendar.TimeOnWorkingDays(stretch.From, stretch.To);

            if (!stretch.Standing.IsCounted)
                continue;

            isIntakeOnly &= stretch.To <= start && stretch.From < start;
            DateTimeOffset from = stretch.From.OrLater(start);
            whole += calendar.TimeOnWorkingDays(from, stretch.To);
            foreach (PausedTime pause in Pauses)
                review += calendar.TimeOnWorkingDays(from.OrLater(pause.From), pause.To is { } resumed && resumed < stretch.To ? resumed : stretch.To);
        }

        return new CycleTime(Task.CompletedAt, whole - review, review, intake) { TaskId = Task.Id, IsIntakeOnly = isIntakeOnly };
    }

    /// <summary>
    ///     What <see cref="Measure" /> gives for each team that had the task, only for those with <paramref name="teamIds" /> unless those are null, or for the whole
    ///     of a task that was with no team.
    /// </summary>
    public IEnumerable<CycleTime> MeasureByTeam(WorkingCalendar calendar, IReadOnlyCollection<long>? teamIds)
    {
        long[] held = Stretches().Select(stretch => stretch.Standing.TeamId).OfType<long>().Distinct().ToArray();
        if (held.Length == 0)
            return teamIds is null && Measure(calendar) is { } whole ? [whole] : [];

        return held.Where(teamId => teamIds is null || teamIds.Contains(teamId))
            .Select(teamId => Measure(calendar, [teamId]) is { } part ? part with { TeamId = teamId } : (CycleTime?)null)
            .OfType<CycleTime>();
    }

    /// <summary>Whether the task was with one of the teams with <paramref name="teamIds" /> before it was completed, or with no team at all.</summary>
    public bool WasWithAny(IReadOnlyCollection<long> teamIds)
    {
        List<TaskStretch> stretches = Stretches();
        return stretches.Any(stretch => IsWithAny(stretch, teamIds)) || stretches.All(stretch => stretch.Standing.TeamId is null);
    }

    private static bool IsWithAny(TaskStretch stretch, IReadOnlyCollection<long> teamIds) => stretch.Standing.TeamId is { } teamId && teamIds.Contains(teamId);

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
            DateTimeOffset to = from.OrLater(step.At);
            stretches.Add(new TaskStretch(from, to, standing));
            standing = standing.After(step);
            from = to;
        }

        stretches.Add(new TaskStretch(from, from.OrLater(Task.CompletedAt), standing));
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
}
