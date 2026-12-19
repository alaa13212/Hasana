using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Import;

/// <summary>A crawled project a load brings in, and whether it already has.</summary>
[PrimaryKey(nameof(LoadId), nameof(ProjectId))]
public sealed class ImportLoadProject
{
    public long LoadId { get; set; }

    /// <summary>The id of the crawled Asana project.</summary>
    public long ProjectId { get; set; }

    /// <summary>Where the project stands among the load's projects, counting from 1.</summary>
    public int Position { get; set; }

    public bool IsDone { get; set; }

    public ImportLoad Load { get; set; } = null!;

    public AsanaProject Project { get; set; } = null!;
}
