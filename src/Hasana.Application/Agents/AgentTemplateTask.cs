// ReSharper disable NotAccessedPositionalProperty.Global, UnusedAutoPropertyAccessor.Global -- an agent reads these answer fields, not this code.

using Hasana.Application.TaskTemplates;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Application.Agents;

/// <summary>The task a Task template makes, or one of its subtasks, as an agent reads it.</summary>
/// <param name="Depth">How many tasks are above it: 0 for the task itself, 1 for its subtasks and on.</param>
public sealed record AgentTemplateTask(long Id, int Depth, string Name, string Description)
{
    /// <summary>How many Working days after the day of use the Start date falls; null for none.</summary>
    public int? StartAfter { get; init; }

    /// <summary>How many Working days after the day of use the Due date falls; null for none.</summary>
    public int? DueAfter { get; init; }

    /// <summary>Who the task is given to; <c>User</c> is whoever uses the template.</summary>
    public required TemplateAssigneeKind AssigneeKind { get; init; }

    /// <summary>The name of the person, team or Template role the task is given to; null for whoever uses the template and for nobody.</summary>
    public string? AssigneeName { get; init; }

    /// <summary>The name of the team it is given to, or of the person's team; null for none.</summary>
    public string? TeamName { get; init; }

    /// <summary>Whether the person it is given to left the team or was deactivated.</summary>
    public bool IsPersonGone { get; init; }

    public bool IsMilestone { get; init; }

    /// <summary>How the task repeats; null for no Repeat.</summary>
    public AgentRepeat? Repeat { get; init; }

    public IReadOnlyList<AgentFieldValue> Fields { get; init; } = [];

    public IReadOnlyList<AgentNamed> Tags { get; init; } = [];

    public IReadOnlyList<AgentNamed> Followers { get; init; } = [];

    /// <summary>The projects besides the template's own that list the task and the agent's person may read.</summary>
    public IReadOnlyList<AgentNamed> Projects { get; init; } = [];

    /// <summary>How many more projects list the task, which the agent's person may not read.</summary>
    public int PrivateProjectCount { get; init; }

    public IReadOnlyList<AgentAttachment> Attachments { get; init; } = [];

    /// <summary>The tasks of the template it waits on, by their ids.</summary>
    public IReadOnlyList<TemplateTaskDependency> BlockedBy { get; init; } = [];

    /// <summary>What is expected on the task, in the order it was added; empty for nothing.</summary>
    public IReadOnlyList<AgentTemplateExpected> Expected { get; init; } = [];

    /// <summary>The task <paramref name="view" /> shows, with what <paramref name="readout" /> read beside it.</summary>
    public static AgentTemplateTask From(TemplateTaskView view, AgentTemplateTaskReadout readout) => new(view.Id, view.Depth, view.Name, readout.Description)
    {
        StartAfter = view.StartAfter,
        DueAfter = view.DueAfter,
        AssigneeKind = view.Assignee.Kind,
        AssigneeName = view.Assignee.Kind switch
        {
            TemplateAssigneeKind.Person => view.PersonName,
            TemplateAssigneeKind.Team => view.TeamName,
            TemplateAssigneeKind.Role => readout.Own?.Roles.FirstOrDefault(role => role.Id == view.Assignee.RoleId)?.Name,
            _ => null,
        },
        TeamName = view.TeamName,
        IsPersonGone = view.IsPersonGone,
        IsMilestone = view.IsMilestone,
        Repeat = view.Repeat is { } pattern ? AgentRepeat.From(pattern) : null,
        Fields = view.Fields.Select(AgentFieldValue.From).ToList(),
        Tags = view.Tags.Select(tag => new AgentNamed(tag.Id, tag.Name)).ToList(),
        Followers = view.Followers.Select(follower => new AgentNamed(follower.Id, follower.Name)).ToList(),
        Projects = view.Projects.Select(project => new AgentNamed(project.Id, project.Name)).ToList(),
        PrivateProjectCount = view.PrivateProjectCount,
        Attachments = view.Files.Select(AgentAttachment.From).ToList(),
        BlockedBy = view.BlockedBy,
        Expected = view.Expected.Select(AgentTemplateExpected.From).ToList(),
    };
}
