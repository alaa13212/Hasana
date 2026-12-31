using Hasana.Domain.Extensions;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Activity;

/// <summary>One entry to record in a task's activity history.</summary>
public readonly record struct ActivityChange(ActivityKind Kind, string? From = null, string? To = null, long? TargetId = null, string? Reason = null)
{
    /// <summary>The id of the person the task is with once the change brought it to Hasana or moved it to a team; null for nobody.</summary>
    public long? AssigneeId { get; init; }

    /// <summary>The id of the team the task is with once the change gave it to a person or a team, brought it to Hasana or made it a Milestone; null for none.</summary>
    public long? AssigneeTeamId { get; init; }

    /// <summary>The value of a Custom field that the change replaced; null for none and for any other kind.</summary>
    public string? Replaced { get; init; }

    /// <summary>The kind of the Custom field that was given a value; null for any other kind of entry.</summary>
    public CustomFieldKind? ValueKind { get; init; }

    /// <summary>The entry of <paramref name="kind" /> about the Expected deliverable that goes by <paramref name="name" />.</summary>
    public static ActivityChange OfExpected(ActivityKind kind, ExpectedDeliverableName name) => new(kind, name.Carries?.ToString(), name.Name);

    /// <summary>The entry for a Start date that moved by <paramref name="move" />.</summary>
    public static ActivityChange StartDateMoved(DateMove move) => new(ActivityKind.StartDateChanged, move.From.ToIsoDate(), move.To.ToIsoDate());

    /// <summary>The entry for a change by hand of <paramref name="task" />'s Due date, or a Milestone's plain date, by <paramref name="move" />.</summary>
    public static ActivityChange DueDateMoved(TaskItem task, DateMove move) =>
        new(task.IsMilestone ? ActivityKind.MilestoneDateChanged : ActivityKind.DueDateChanged, move.From.ToIsoDate(), move.To.ToIsoDate());
}
