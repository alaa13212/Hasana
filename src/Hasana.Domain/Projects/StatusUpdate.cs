using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Projects;

/// <summary>A Delivery project's report of how it is going.</summary>
[Index(nameof(ProjectId), nameof(PostedAt))]
public sealed class StatusUpdate : StatusUpdateBase<StatusUpdateValue>, IWorkRecord
{
    public long ProjectId { get; set; }

    /// <summary>Whether the author's agent posted the update for them.</summary>
    public bool IsByAgent { get; set; }

    /// <summary>The progress frozen when the update was posted; null for an imported update.</summary>
    public ProgressSnapshot? Progress { get; set; }

    public Project Project { get; set; } = null!;
}
