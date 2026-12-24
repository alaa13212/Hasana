using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.TaskTemplates;

/// <summary>A dependency between two subtasks of one <see cref="TaskTemplate" />.</summary>
[PrimaryKey(nameof(BlockingTaskId), nameof(BlockedTaskId))]
[Index(nameof(BlockedTaskId))]
public sealed class TemplateDependency : IWorkRecord
{
    public long BlockingTaskId { get; set; }

    public long BlockedTaskId { get; set; }

    public DependencyType Type { get; set; }

    public TaskTemplateTask BlockingTask { get; set; } = null!;

    public TaskTemplateTask BlockedTask { get; set; } = null!;
}
