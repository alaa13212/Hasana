using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Projects;

/// <summary>A Delivery project's report of how it is going.</summary>
[Index(nameof(ProjectId), nameof(PostedAt))]
public sealed class StatusUpdate : StatusUpdateBase<StatusUpdateValue>, IWorkRecord
{
    public long ProjectId { get; set; }

    /// <summary>The id of the person who posted the update; null for an imported update by a Former Asana user.</summary>
    public long? AuthorId { get; set; }

    /// <summary>Whether the author's agent posted the update for them.</summary>
    public bool IsByAgent { get; set; }

    /// <summary>Whether the update came from Asana.</summary>
    public bool IsImported { get; set; }

    /// <summary>The progress frozen when the update was posted; null for an imported update.</summary>
    public ProgressSnapshot? Progress { get; set; }

    public Project Project { get; set; } = null!;

    /// <summary>The person who posted the update; null as <see cref="AuthorId" /> is.</summary>
    public Person? Author { get; set; }
}
