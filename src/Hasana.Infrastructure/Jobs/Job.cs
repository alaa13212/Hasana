using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Jobs;

/// <summary>A queued background job.</summary>
[Index(nameof(RunAt))]
internal sealed class Job
{
    public long Id { get; set; }

    /// <summary>The name of the job's type.</summary>
    [StringLength(500)] public string Type { get; set; } = string.Empty;

    [Column(TypeName = "jsonb")] public string Payload { get; set; } = string.Empty;

    public DateTimeOffset RunAt { get; set; }

    /// <summary>The number of times a worker has claimed the job.</summary>
    public int Attempts { get; set; }

    /// <summary>When the claim of the worker running the job expires.</summary>
    public DateTimeOffset? LeasedUntil { get; set; }

    public string? LastError { get; set; }

    /// <summary>When the job ran out of attempts.</summary>
    public DateTimeOffset? FailedAt { get; set; }
}
