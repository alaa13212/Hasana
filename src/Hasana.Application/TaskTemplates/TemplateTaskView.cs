using Hasana.Domain.TaskTemplates;

namespace Hasana.Application.TaskTemplates;

/// <summary>The task a Task template makes, or one of its subtasks, as the template's page shows it.</summary>
public sealed record TemplateTaskView
{
    /// <summary>How many tasks are above it: 0 for the task itself, 1 for its subtasks and on.</summary>
    public required int Depth { get; init; }

    public required string Name { get; init; }

    /// <summary>The description as Markdown, as it is edited; empty for a caller who may not change the template.</summary>
    public required string Description { get; init; }

    public required string DescriptionHtml { get; init; }

    /// <summary>How many Working days after the day of use the Start date falls; null for none.</summary>
    public required int? StartAfter { get; init; }

    /// <summary>How many Working days after the day of use the Due date falls; null for none.</summary>
    public required int? DueAfter { get; init; }

    public required TemplateAssignee Assignee { get; init; }

    /// <summary>The name of the person it is given to; null for none.</summary>
    public required string? PersonName { get; init; }

    /// <summary>The name of the team it is given to, or of the person's team; null for none.</summary>
    public required string? TeamName { get; init; }

    /// <summary>Whether the person it is given to left the team or was deactivated.</summary>
    public required bool IsPersonGone { get; init; }

    /// <summary>The view of <paramref name="task" />, whose assignee is loaded.</summary>
    public static TemplateTaskView From(TaskTemplateTask task, TemplateTaskReadout readout) => new()
    {
        Depth = task.Depth,
        Name = task.Name,
        Description = readout.Description,
        DescriptionHtml = readout.DescriptionHtml,
        StartAfter = task.StartAfter,
        DueAfter = task.DueAfter,
        Assignee = TemplateAssignee.From(task),
        PersonName = task.Assignee?.Name,
        TeamName = task.AssigneeTeam?.Name,
        IsPersonGone = readout.IsPersonGone,
    };
}
