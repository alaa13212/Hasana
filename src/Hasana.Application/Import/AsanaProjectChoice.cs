namespace Hasana.Application.Import;

/// <summary>Whether the crawl takes a project.</summary>
public sealed class AsanaProjectChoice
{
    public long ProjectId { get; set; }

    public bool IsIncluded { get; set; }
}
