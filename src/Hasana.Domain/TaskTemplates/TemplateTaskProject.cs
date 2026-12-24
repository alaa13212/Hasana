using Hasana.Domain.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.TaskTemplates;

/// <summary>A project besides the template's own that lists the task made from a <see cref="TaskTemplateTask" />.</summary>
[PrimaryKey(nameof(TaskTemplateTaskId), nameof(ProjectId))]
[Index(nameof(ProjectId))]
public sealed class TemplateTaskProject : IWorkRecord
{
    public long TaskTemplateTaskId { get; set; }

    public long ProjectId { get; set; }

    public TaskTemplateTask TaskTemplateTask { get; set; } = null!;

    public Project Project { get; set; } = null!;
}
