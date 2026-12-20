using Hasana.Domain.Tasks;

namespace Hasana.Application.Import;

/// <summary>A task a load brought in, as the import page names it: its id, its project and its name.</summary>
public sealed record ImportedTaskView(long Id, long ProjectId, string Name)
{
    public static ImportedTaskView From(TaskItem task) => new(task.Id, task.ProjectId, task.Name);
}
