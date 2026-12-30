namespace Hasana.Application.Import;

/// <summary>The first rows of the crawled projects the caller may see, of which there are <paramref name="Count" />.</summary>
/// <param name="IsClosed">Whether the import was closed, which leaves the mapping read only.</param>
public readonly record struct AsanaMappingProjects(IReadOnlyList<ProjectMappingRow> Rows, int Count, bool IsClosed)
{
    /// <summary>How many of all the caller's rows await Sign-off.</summary>
    public int AwaitingCount { get; init; }

    /// <summary>How many of all the caller's rows were sent back.</summary>
    public int SentBackCount { get; init; }
}
