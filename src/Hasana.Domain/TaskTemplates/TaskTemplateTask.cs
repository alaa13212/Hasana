using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.People;
using Hasana.Domain.Positions;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.TaskTemplates;

/// <summary>The task a <see cref="TaskTemplate" /> makes, or one of its subtasks at any depth.</summary>
[Index(nameof(TaskTemplateId), nameof(Position))]
[Index(nameof(AssigneeId))]
[Index(nameof(AssigneeTeamId))]
public sealed class TaskTemplateTask : IWorkRecord, IPositioned, IDescribed
{
    public long Id { get; set; }

    public long TaskTemplateId { get; set; }

    /// <summary>Where the task stands in its template, counting from 1: a subtask after the task it is under and that task's earlier subtasks.</summary>
    public int Position { get; set; }

    /// <summary>How many tasks are above it: 0 for the task itself, 1 for its subtasks and on.</summary>
    public int Depth { get; set; }

    [StringLength(TaskItem.MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>The description as stored Markdown; empty for none.</summary>
    [StringLength(TaskItem.MAX_DESCRIPTION_LENGTH)] public string Description { get; private set; } = string.Empty;

    /// <summary>How many times the description was written.</summary>
    public int DescriptionVersion { get; private set; }

    /// <summary>The last save of the description that an editor numbered.</summary>
    public SaveTurn DescriptionTurn { get; set; } = new();

    /// <summary>How many Working days after the day of use the Start date falls; null for none.</summary>
    public int? StartAfter { get; set; }

    /// <summary>How many Working days after the day of use the Due date falls; null for none.</summary>
    public int? DueAfter { get; set; }

    public TemplateAssigneeKind AssigneeKind { get; set; }

    /// <summary>The id of the person the task is given to; null unless <see cref="AssigneeKind" /> is a person.</summary>
    public long? AssigneeId { get; set; }

    /// <summary>The id of the team the task is given to, or of the person's team it was picked from; null when neither is named.</summary>
    public long? AssigneeTeamId { get; set; }

    /// <summary>Whether the task is a Milestone, which only a template of a Delivery project makes.</summary>
    public bool IsMilestone { get; set; }

    /// <summary>The Repeat of the task; null for none.</summary>
    public TemplateRepeat? Repeat { get; set; }

    public TaskTemplate TaskTemplate { get; set; } = null!;

    public Person? Assignee { get; set; }

    public Team? AssigneeTeam { get; set; }

    public List<TemplateTaskField> Fields { get; set; } = new();

    public List<TemplateTaskTag> Tags { get; set; } = new();

    public List<TemplateTaskFollower> Followers { get; set; } = new();

    public List<TemplateTaskProject> Projects { get; set; } = new();

    /// <summary>The files and links the task gets copies of.</summary>
    public List<Attachment> Attachments { get; set; } = new();

    /// <summary>The dependencies in which the task waits on another.</summary>
    public List<TemplateDependency> BlockedBy { get; set; } = new();

    /// <summary>Replaces the description.</summary>
    public void Describe(StoredText description)
    {
        Description = description.Value;
        DescriptionVersion++;
    }
}
