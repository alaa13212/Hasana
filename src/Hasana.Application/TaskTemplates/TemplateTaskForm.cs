using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Application.TaskTemplates;

/// <summary>The task a Task template makes, or one of its subtasks, as it is saved.</summary>
public sealed class TemplateTaskForm
{
    /// <summary>How many tasks are above it: 0 for the task itself, 1 for its subtasks and on.</summary>
    public int Depth { get; set; }

    [RequiredText(Refusal.MissingTaskName, TaskItem.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;

    /// <summary>The description as Markdown; empty for none.</summary>
    [MaxTextLength(Refusal.DescriptionTooLong, TaskItem.MAX_TYPED_DESCRIPTION_LENGTH)]
    public string Description { get; set; } = string.Empty;

    /// <summary>How many Working days after the day of use the Start date falls; null for none.</summary>
    [CountUpTo(Refusal.InvalidTemplateDays, TaskTemplate.MAX_DAYS_AFTER_USE)]
    public int? StartAfter { get; set; }

    /// <summary>How many Working days after the day of use the Due date falls; null for none.</summary>
    [CountUpTo(Refusal.InvalidTemplateDays, TaskTemplate.MAX_DAYS_AFTER_USE)]
    public int? DueAfter { get; set; }

    public TemplateAssignee Assignee { get; set; } = TemplateAssignee.NOBODY;

    /// <summary>The answers that keep <paramref name="task" /> as it is.</summary>
    public static TemplateTaskForm From(TemplateTaskView task) => new()
    {
        Depth = task.Depth,
        Name = task.Name,
        Description = task.Description,
        StartAfter = task.StartAfter,
        DueAfter = task.DueAfter,
        Assignee = task.Assignee,
    };

    /// <summary>Why no task can have the dates: <see cref="Refusal.StartDateNeedsDueDate" /> or <see cref="Refusal.StartDateAfterDueDate" />; null when one can.</summary>
    public Refusal? CheckDates()
    {
        if (StartAfter is null)
            return null;

        if (DueAfter is null)
            return Refusal.StartDateNeedsDueDate;

        return StartAfter > DueAfter ? Refusal.StartDateAfterDueDate : null;
    }
}
