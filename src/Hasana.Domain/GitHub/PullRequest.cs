using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Reviews;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.GitHub;

/// <summary>The GitHub pull request a deliverable is, as last read.</summary>
[Index(nameof(DeliverableId), IsUnique = true)]
[Index(nameof(Owner), nameof(Repository), nameof(Number))]
public sealed class PullRequest : IWorkRecord
{
    public const int MAX_NAME_LENGTH = 100;
    public const int MAX_TITLE_LENGTH = 300;
    public const int MAX_ADDRESS_LENGTH = 500;

    public long Id { get; set; }

    public long DeliverableId { get; set; }

    /// <summary>The owner of the repository, in lower case.</summary>
    [StringLength(MAX_NAME_LENGTH)] public string Owner { get; set; } = string.Empty;

    /// <summary>The name of the repository, in lower case.</summary>
    [StringLength(MAX_NAME_LENGTH)] public string Repository { get; set; } = string.Empty;

    public int Number { get; set; }

    /// <summary>The address of the pull request's page.</summary>
    [StringLength(MAX_ADDRESS_LENGTH)] public string Url { get; set; } = string.Empty;

    [StringLength(MAX_TITLE_LENGTH)] public string Title { get; set; } = string.Empty;

    public PullRequestState State { get; set; }

    public bool IsDraft { get; set; }

    /// <summary>Whether GitHub could not be read the last time, leaving what is shown from before.</summary>
    public bool IsUnreadable { get; set; }

    /// <summary>Whether it is approved and waits to be merged, as its round asks.</summary>
    public bool IsAwaitingMerge { get; set; }

    /// <summary>The GitHub names of the people and teams whose review is requested.</summary>
    public List<string> RequestedNames { get; set; } = new();

    /// <summary>How many approvals by people with write access stand.</summary>
    public int Approvals { get; set; }

    public DateTimeOffset ReadAt { get; set; }

    /// <summary>When a read was last queued because the task was opened; null for never.</summary>
    public DateTimeOffset? ReadRequestedAt { get; set; }

    public Deliverable Deliverable { get; set; } = null!;
}
