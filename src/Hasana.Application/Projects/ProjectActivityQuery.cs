namespace Hasana.Application.Projects;

/// <summary>Which page of a project's Project activity to read.</summary>
public sealed class ProjectActivityQuery
{
    public long ProjectId { get; set; }

    /// <summary>The earliest entry already read, whose earlier entries come next; null for the newest page.</summary>
    public ProjectActivityPlace? Before { get; set; }
}
