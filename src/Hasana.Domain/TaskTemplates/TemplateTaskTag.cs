using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.TaskTemplates;

/// <summary>A tag a <see cref="TaskTemplateTask" /> puts on the task made from it.</summary>
[PrimaryKey(nameof(TaskTemplateTaskId), nameof(TagId))]
[Index(nameof(TagId))]
public sealed class TemplateTaskTag : IWorkRecord
{
    public long TaskTemplateTaskId { get; set; }

    public long TagId { get; set; }

    public TaskTemplateTask TaskTemplateTask { get; set; } = null!;

    public Tag Tag { get; set; } = null!;
}
