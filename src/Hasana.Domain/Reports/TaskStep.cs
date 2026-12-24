using System.Linq.Expressions;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Reports;

/// <summary>An entry of a task's Activity history that Cycle time is worked out from.</summary>
public readonly record struct TaskStep(long TaskId, ActivityKind Kind, DateTimeOffset At, string? From, string? To)
{
    /// <summary>The kinds of entry Cycle time is worked out from.</summary>
    public static readonly IReadOnlyList<ActivityKind> KINDS =
        [.. ActivityKindExtensions.PLACING_KINDS, ActivityKind.StatusChanged, ActivityKind.StartDateChanged, ActivityKind.MilestoneMarked, ActivityKind.MilestoneUnmarked];

    /// <summary>The step of an entry.</summary>
    public static readonly Expression<Func<TaskActivity, TaskStep>> FROM_ENTRY = entry => new TaskStep(entry.TaskId, entry.Kind, entry.At, entry.From, entry.To)
    {
        TargetId = entry.TargetId,
        AssigneeId = entry.AssigneeId,
        AssigneeTeamId = entry.AssigneeTeamId,
    };

    /// <summary>The id of what the entry names.</summary>
    public long? TargetId { get; init; }

    /// <summary>The id of the person the task was with after an entry that does not name them as its target.</summary>
    public long? AssigneeId { get; init; }

    /// <summary>The id of the team a task came to Hasana with.</summary>
    public long? AssigneeTeamId { get; init; }

    /// <summary>Whether the entry says who the task is with.</summary>
    public bool IsPlacing => ActivityKindExtensions.PLACING_KINDS.Contains(Kind);

    /// <summary>The id of the person the entry leaves the task with; null for nobody.</summary>
    public long? PersonId => ActivityKindExtensions.GIVING_KINDS.Contains(Kind) ? TargetId : AssigneeId;

    /// <summary>Whether the entry says the task came from an import.</summary>
    public bool IsImport => Kind == ActivityKind.ImportedFromAsana;

    /// <summary>Whether the entry leaves the task with a team, or a person in one.</summary>
    public bool IsToTeam => !ActivityKindExtensions.ARRIVAL_KINDS.Contains(Kind) || AssigneeTeamId is not null;

    /// <summary>The status the entry says the task left.</summary>
    public WorkStatus StatusBefore => Enum.Parse<WorkStatus>(From!);

    /// <summary>The status the entry says the task went to.</summary>
    public WorkStatus StatusAfter => Enum.Parse<WorkStatus>(To!);
}
