using Hasana.Domain.Goals;
using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Import;

/// <summary>Something Asana held that does not arrive as it was, with its name and its day in Asana where it has them.</summary>
internal readonly record struct ReportedLoss(ImportReportKind Kind, string? Subject = null, DateOnly? Date = null)
{
    /// <summary>The Asana id of what was lost or changed, for a milestone made a task.</summary>
    public string? Gid { get; init; }

    /// <summary>The name of the task the subject waits on, for a dropped dependency.</summary>
    public string? WaitsOn { get; init; }

    /// <summary>The name of the Task template the loss is of; null for none.</summary>
    public string? Template { get; init; }

    /// <summary>The name of the Asana team of a project template.</summary>
    public string? TeamName { get; init; }

    /// <summary>The names of the roles of a project template; null for none.</summary>
    public IReadOnlyList<string>? RoleNames { get; init; }

    /// <summary>The id of the newest imported project made from a project template.</summary>
    public long? ProjectId { get; init; }

    /// <summary>How far the goal was in Asana, for one that arrived at another figure; null for nowhere.</summary>
    public GoalStanding? AsanaFigure { get; init; }

    /// <summary>How far the goal is as it arrived, for one that arrived at another figure than Asana's; null for nowhere.</summary>
    public GoalStanding? Figure { get; init; }
}
