using Hasana.Application.Intake;
using Hasana.Application.MyWork;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Components;

/// <summary>What the Today strip and Up next are made of: what the person should see to today, their My Tasks and the Intakes they triage.</summary>
public sealed record Attention(TodayView Today, MyTasks Mine, IReadOnlyList<IntakeGroup> Intake)
{
    /// <summary>The same with <paramref name="change" /> made to its task, which leaves once it is closed.</summary>
    public Attention WithRow(RowChange change) => change is { IsRemoval: false, IsClosing: false }
        ? this with { Mine = Mine.WithRow(change), Today = Today.Settling(change.TaskId, change.Settled) }
        : new Attention(Today.Without(change.TaskId), Mine.WithRow(RowChange.RemovalOf(change.TaskId)), Intake.WithRow(RowChange.RemovalOf(change.TaskId)));

    /// <summary>The lines of the Today strip, in order.</summary>
    public IReadOnlyList<AttentionLine> TodayLines(IStringLocalizer<Strings> localizer) =>
    [
        .. Today.Tasks.Select(task => AttentionLine.From(task, localizer)),
        .. Today.Answers.Select(answer => AttentionLine.From(answer, localizer)),
        .. Today.Intake.Select(item => AttentionLine.From(item, localizer)),
        .. Today.StatusUpdates.Select(owed => AttentionLine.From(owed, localizer)),
    ];

    /// <summary>What waits for the person outside the Today strip, the soonest date first and what has no date last.</summary>
    public IReadOnlyList<AttentionLine> NextLines(IStringLocalizer<Strings> localizer)
    {
        IReadOnlyList<MyTaskRow> rows = Mine.YourMove;
        HashSet<(long, OwedKind)> shown = Today.Answers.Select(answer => (answer.OnTask.TaskId, answer.OnTask.Owed.Kind)).ToHashSet();
        List<OwedOnTask> owed = rows.SelectMany(row => row.Owed, (row, ofKind) => new OwedOnTask(row.Task.Id, row.Task.Name, ofKind))
            .Where(answers => !shown.Contains((answers.TaskId, answers.Owed.Kind)))
            .ToList();
        HashSet<long> listed = [.. owed.Select(answers => answers.TaskId), .. Today.Tasks.Select(task => task.TaskId)];
        HashSet<long> late = Today.Intake.Select(item => item.TaskId).ToHashSet();
        return owed.Select(answers => AttentionLine.OwedNext(answers, localizer))
            .Concat(Intake.SelectMany(group => AttentionLine.IntakeNext(group.Without(late), localizer)))
            .Concat(rows.Where(row => row.IsAssigned && !listed.Contains(row.Task.Id)).Select(row => AttentionLine.AssignedNext(row, localizer)))
            .OrderBy(line => line.DueDate ?? DateOnly.MaxValue)
            .ToList();
    }
}
