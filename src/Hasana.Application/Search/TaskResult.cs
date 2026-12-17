using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Search;

/// <summary>A task a search found; <c>ProjectId</c> and <c>ProjectName</c> name the project whose page shows it to the searcher, or are null when no readable project page does.</summary>
public sealed record TaskResult(long Id, string Name, WorkStatus Status, long? ProjectId, string? ProjectName, string? StatusName = null)
{
    /// <summary>The result for <paramref name="task" /> with <paramref name="page" />, the project whose page shows it to the searcher, or null when no readable project page does.</summary>
    public static TaskResult From(TaskItem task, Project? page) => new(task.Id, task.Name, task.Status, page?.Id, page?.Name, task.PendingTypeName);
}
