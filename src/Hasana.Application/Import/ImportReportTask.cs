using Hasana.Application.Projects;

namespace Hasana.Application.Import;

/// <summary>The task an entry of the Import report is about: its name now, and the path that opens it, null for a reader no page shows it to.</summary>
public sealed record ImportReportTask(string Name, string? Path)
{
    /// <summary>The task named <paramref name="name" />, with its id and that of the project whose page shows it, null for none.</summary>
    public static ImportReportTask Of(string name, (long Id, long? ProjectId) place) => new(name, place.ProjectId is { } projectId ? ProjectLink.TaskPathOf(projectId, place.Id) : null);
}
