using Hasana.Application.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Selections;

/// <summary>A selected task as it is copied: its name and the path of the page that shows it, which starts with a slash.</summary>
public sealed record SelectedTaskLink(long TaskId, string Name, string Path)
{
    /// <summary>The project whose page shows the task; null when the reader may read none that lists it.</summary>
    public long? ProjectId { get; init; }

    /// <summary>The link to <paramref name="task" />, which the page of the project with <paramref name="pageProjectId" /> shows, or that of its own project when null.</summary>
    public static SelectedTaskLink From(TaskItem task, long? pageProjectId) =>
        new(task.Id, task.Name, ProjectLink.TaskPathOf(pageProjectId ?? task.ProjectId, task.Id)) { ProjectId = pageProjectId };
}
