using System.Text.Json.Serialization;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Application.TaskTemplates;

/// <summary>The task a Task template makes, or one of its subtasks, as it is saved.</summary>
public sealed class TemplateTaskForm
{
    /// <summary>What tells the task apart in its template: its id once it is saved, or a negative number of the caller's; 0 for a new task that no other names.</summary>
    public long Key { get; set; }

    /// <summary>How many tasks are above it: 0 for the task itself, 1 for its subtasks and on.</summary>
    public int Depth { get; set; }

    [RequiredText(Refusal.MissingTaskName, TaskItem.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;

    /// <summary>The description of a new task as Markdown, empty for none; that of a saved one stays as it is.</summary>
    [MaxTextLength(Refusal.DescriptionTooLong, TaskItem.MAX_TYPED_DESCRIPTION_LENGTH)]
    public string Description { get; set; } = string.Empty;

    /// <summary>How many Working days after the day of use the Start date falls; null for none.</summary>
    [CountUpTo(Refusal.InvalidTemplateDays, TaskTemplate.MAX_DAYS_AFTER_USE)]
    public int? StartAfter { get; set; }

    /// <summary>How many Working days after the day of use the Due date falls; null for none.</summary>
    [CountUpTo(Refusal.InvalidTemplateDays, TaskTemplate.MAX_DAYS_AFTER_USE)]
    public int? DueAfter { get; set; }

    public TemplateAssignee Assignee { get; set; } = TemplateAssignee.NOBODY;

    /// <summary>Whether the task is a Milestone.</summary>
    public bool IsMilestone { get; set; }

    /// <summary>How the task repeats; no kind for no Repeat.</summary>
    public RepeatPatternForm Repeat { get; set; } = new() { Kind = null };

    /// <summary>The values of its custom fields; an empty one is as none.</summary>
    public List<TemplateFieldForm> Fields { get; set; } = new();

    public List<long> TagIds { get; set; } = new();

    public List<long> FollowerIds { get; set; } = new();

    /// <summary>The ids of the projects besides the template's own that list the task, those the caller may not read left out.</summary>
    public List<long> ProjectIds { get; set; } = new();

    [LeftOut(Refusal.FilesStillUploading, When = nameof(IsUploading))]
    [LeftOut(Refusal.InvalidLink, When = nameof(HasWrongFile))]
    public List<TemplateFile> Files { get; set; } = new();

    /// <summary>Whether files for the task are on their way.</summary>
    [JsonIgnore]
    public bool IsUploading { get; set; }

    /// <summary>Whether one of the files is neither an attachment nor a link that can be attached.</summary>
    [JsonIgnore]
    public bool HasWrongFile => Files.Any(file => !file.IsValid);

    /// <summary>The subtasks of the template the task waits on; none for the task the template makes.</summary>
    public List<TemplateTaskDependency> BlockedBy { get; set; } = new();

    /// <summary>What is expected on the task, in the order it was added.</summary>
    [MaxCount(Refusal.ExpectedDeliverableLimitReached, ExpectedDeliverable.MAX_PER_TASK)]
    public List<TemplateExpectedForm> Expected { get; set; } = new();

    /// <summary>The task and those of its answers that carry rules of their own.</summary>
    [JsonIgnore]
    public IEnumerable<object> Parts => [this, Repeat, .. Fields, .. Expected];

    /// <summary>The answers that keep <paramref name="task" /> as it is.</summary>
    public static TemplateTaskForm From(TemplateTaskView task) => new()
    {
        Key = task.Id,
        Depth = task.Depth,
        Name = task.Name,
        Description = task.Description,
        StartAfter = task.StartAfter,
        DueAfter = task.DueAfter,
        Assignee = task.Assignee,
        IsMilestone = task.IsMilestone,
        Repeat = RepeatPatternForm.Of(task.Repeat),
        Fields = task.Fields.Select(TemplateFieldForm.From).ToList(),
        TagIds = task.Tags.Select(tag => tag.Id).ToList(),
        FollowerIds = task.Followers.Select(follower => follower.Id).ToList(),
        ProjectIds = task.Projects.Select(project => project.Id).ToList(),
        Files = task.Files.Select(file => new TemplateFile(file.Name, file.Id, file.Url)).ToList(),
        BlockedBy = task.BlockedBy.ToList(),
        Expected = task.Expected.Select(TemplateExpectedForm.From).ToList(),
    };

    /// <summary>
    ///     Why no task can have the dates: <see cref="Refusal.RepeatNeedsDueDate" />, <see cref="Refusal.StartDateNotOnMilestone" />, <see cref="Refusal.StartDateNeedsDueDate" />
    ///     or <see cref="Refusal.StartDateAfterDueDate" />; null when one can.
    /// </summary>
    public Refusal? CheckDates()
    {
        if (Repeat.Kind is not null && DueAfter is null)
            return Refusal.RepeatNeedsDueDate;

        if (IsMilestone && StartAfter is not null)
            return Refusal.StartDateNotOnMilestone;

        if (StartAfter is null)
            return null;

        if (DueAfter is null)
            return Refusal.StartDateNeedsDueDate;

        return StartAfter > DueAfter ? Refusal.StartDateAfterDueDate : null;
    }
}
