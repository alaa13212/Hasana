namespace Hasana.Application.Projects;

/// <summary>A project's Status updates, <c>Latest</c> in full and those <c>Earlier</c> newest first.</summary>
public sealed record StatusUpdateList(bool CanPost, StatusUpdateView? Latest, IReadOnlyList<StatusUpdateSummary> Earlier)
{
    /// <summary>Whether the project is Status late: an update is past its due day.</summary>
    public bool IsStatusLate { get; init; }
}
