using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Projects;

/// <summary>A Delivery project's report of how it is going.</summary>
[Index(nameof(ProjectId), nameof(PostedAt))]
public sealed class StatusUpdate : StatusUpdateBase<StatusUpdateValue>, IWorkRecord
{
    /// <summary>Whether an update gives its project a status while it is the latest: any but a Complete one of an open project.</summary>
    public static readonly Expression<Func<StatusUpdate, bool>> GIVES_STATUS = update => update.Value != StatusUpdateValue.Complete || update.Project.CompletedAt != null;

    public long ProjectId { get; set; }

    /// <summary>Whether the author's agent posted the update for them.</summary>
    public bool IsByAgent { get; set; }

    /// <summary>The progress frozen when the update was posted; null for an imported update.</summary>
    public ProgressSnapshot? Progress { get; set; }

    public Project Project { get; set; } = null!;
}
