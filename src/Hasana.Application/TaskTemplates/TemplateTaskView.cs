using Hasana.Application.Attachments;
using Hasana.Application.People;
using Hasana.Application.Reviews;
using Hasana.Application.RichText;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Application.TaskTemplates;

/// <summary>The task a Task template makes, or one of its subtasks, as the template's page shows it.</summary>
public sealed record TemplateTaskView : IDescribedItem
{
    public required long Id { get; init; }

    /// <summary>How many tasks are above it: 0 for the task itself, 1 for its subtasks and on.</summary>
    public required int Depth { get; init; }

    public required string Name { get; init; }

    /// <summary>The description as Markdown, as it is edited; empty for a caller who may not change the template.</summary>
    public required string Description { get; init; }

    public required string DescriptionHtml { get; init; }

    /// <summary>Which writing of the description it is.</summary>
    public int DescriptionVersion { get; init; }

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

    /// <summary>Whether the team it is given to, or the person's team, is retired.</summary>
    public bool IsTeamRetired { get; init; }

    /// <summary>The name of the deleted team it was given to before nobody; null for none.</summary>
    public string? DeletedTeamName { get; init; }

    public required bool IsMilestone { get; init; }

    /// <summary>How the task repeats; null for no Repeat.</summary>
    public required RepeatPattern? Repeat { get; init; }

    /// <summary>The custom fields it gives a value, those of projects the caller may not read left out.</summary>
    public required IReadOnlyList<TaskFieldView> Fields { get; init; }

    /// <summary>Its tags, by name, those only projects the caller may not read list left out.</summary>
    public required IReadOnlyList<TagSummary> Tags { get; init; }

    /// <summary>Its Followers, by name, deactivated ones too.</summary>
    public required IReadOnlyList<PersonSummary> Followers { get; init; }

    /// <summary>The projects besides the template's own that list the task and the caller may read, by name.</summary>
    public required IReadOnlyList<TemplateProject> Projects { get; init; }

    /// <summary>How many more projects list the task, which the caller may not read.</summary>
    public required int PrivateProjectCount { get; init; }

    public required IReadOnlyList<AttachmentView> Files { get; init; }

    /// <summary>The subtasks of the template it waits on, by their <see cref="Id" />.</summary>
    public required IReadOnlyList<TemplateTaskDependency> BlockedBy { get; init; }

    /// <summary>What is expected on the task, in the order it was added.</summary>
    public IReadOnlyList<ExpectedDeliverableView> Expected { get; init; } = [];

    /// <summary>The view of <paramref name="task" />, whose assignee, Followers, Expected deliverables, attachments and dependencies are loaded.</summary>
    public static TemplateTaskView From(TaskTemplateTask task, TemplateTaskReadout readout) => new()
    {
        Id = task.Id,
        Depth = task.Depth,
        Name = task.Name,
        Description = readout.Description,
        DescriptionHtml = readout.DescriptionHtml,
        DescriptionVersion = task.DescriptionVersion,
        StartAfter = task.StartAfter,
        DueAfter = task.DueAfter,
        Assignee = TemplateAssignee.From(task),
        PersonName = task.Assignee?.Name,
        TeamName = task.AssigneeTeam?.Name,
        IsPersonGone = readout.IsPersonGone,
        IsTeamRetired = task.AssigneeTeam is { IsRetired: true },
        DeletedTeamName = task.DeletedTeam?.Name,
        IsMilestone = task.IsMilestone,
        Repeat = task.Repeat?.Pattern,
        Fields = readout.Fields,
        Tags = readout.Tags,
        Followers = PersonSummary.ByName(task.Followers.Select(follower => follower.Person)),
        Projects = readout.Projects,
        PrivateProjectCount = task.Projects.Count - readout.Projects.Count,
        Files = AttachmentView.ListOf(task.Attachments, _ => false),
        BlockedBy = task.BlockedBy.Select(link => new TemplateTaskDependency(link.BlockingTaskId, link.Type)).ToList(),
        Expected = task.Expected.OrderBy(expected => expected.Id).Select(ExpectedDeliverableView.From).ToList(),
    };
}
