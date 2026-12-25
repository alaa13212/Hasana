// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

using Hasana.Domain.Tasks;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Application.TaskTemplates;

/// <summary>A task made from a Task template that waits in the Intake of a team or goes without part of what the template plans for it.</summary>
/// <param name="TeamName">The name of the team the task was given to; null for none.</param>
public sealed record DivertedTask(long Id, string Name, string? TeamName)
{
    /// <summary>Whether the task waits in the team's Intake.</summary>
    public bool IsInIntake { get; init; }

    /// <summary>Whether the template gives the task to a person, who did not get it.</summary>
    public bool IsPersonLeftOut { get; init; }

    /// <summary>Whether the planned Due date became the Requested date.</summary>
    public bool IsDueDateRequested { get; init; }

    /// <summary>Whether the task has no Start date where the template plans one.</summary>
    public bool IsStartDateLeftOut { get; init; }

    /// <summary>Whether the task does not repeat where the template has it repeat.</summary>
    public bool IsRepeatLeftOut { get; init; }

    /// <summary>What became of <paramref name="task" />, made as <paramref name="plan" /> says and read with its assignee's team; null when it went as planned.</summary>
    public static DivertedTask? From(TaskItem task, TaskTemplateTask plan)
    {
        DivertedTask diverted = new(task.Id, task.Name, task.AssigneeTeam?.Name)
        {
            IsInIntake = task.IsInIntake,
            IsPersonLeftOut = plan.AssigneeKind is TemplateAssigneeKind.Person or TemplateAssigneeKind.User && task.AssigneeId is null,
            IsDueDateRequested = plan.DueAfter is not null && task.DueDate is null,
            IsStartDateLeftOut = plan.StartAfter is not null && task.StartDate is null,
            IsRepeatLeftOut = plan.Repeat is not null && task.Repeat is null,
        };
        return diverted is { IsInIntake: false, IsPersonLeftOut: false, IsDueDateRequested: false, IsStartDateLeftOut: false, IsRepeatLeftOut: false } ? null : diverted;
    }
}
