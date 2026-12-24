using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.TaskTemplates;

/// <summary>A person who follows the task made from a <see cref="TaskTemplateTask" />.</summary>
[PrimaryKey(nameof(TaskTemplateTaskId), nameof(PersonId))]
[Index(nameof(PersonId))]
public sealed class TemplateTaskFollower : IWorkRecord
{
    public long TaskTemplateTaskId { get; set; }

    public long PersonId { get; set; }

    public TaskTemplateTask TaskTemplateTask { get; set; } = null!;

    public Person Person { get; set; } = null!;
}
