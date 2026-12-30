using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Activity;
using Hasana.Domain.People;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Tasks;
using Hasana.Domain.TaskTemplates;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Templates;

/// <summary>A change of the description of a project template or of a task of a Task template: who made it and the descriptions before and after, as stored.</summary>
[Index(nameof(ProjectTemplateId), nameof(At))]
[Index(nameof(TemplateTaskId), nameof(At))]
public sealed class TemplateDescriptionChange : IDescriptionEntry, IDescriptionRevision
{
    public long Id { get; set; }

    /// <summary>The id of the project template; null for a task of a Task template.</summary>
    public long? ProjectTemplateId { get; set; }

    /// <summary>The id of the task of a Task template; null for a project template.</summary>
    public long? TemplateTaskId { get; set; }

    public long? ActorId { get; set; }

    public ActorKind ActorKind { get; set; }

    public DateTimeOffset At { get; set; }

    [StringLength(TaskItem.MAX_DESCRIPTION_LENGTH)] public string Before { get; set; } = string.Empty;

    [StringLength(TaskItem.MAX_DESCRIPTION_LENGTH)] public string After { get; set; } = string.Empty;

    public int Version { get; set; }

    public IDescriptionRevision DescriptionRevision => this;

    [DeleteBehavior(DeleteBehavior.Cascade)]
    public ProjectTemplate? ProjectTemplate { get; set; }

    [DeleteBehavior(DeleteBehavior.Cascade)]
    public TaskTemplateTask? TemplateTask { get; set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public Person? Actor { get; set; }
}
