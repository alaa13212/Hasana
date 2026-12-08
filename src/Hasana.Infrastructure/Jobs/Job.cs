using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Jobs;

/// <summary>A queued background job; the row is deleted once the job succeeds.</summary>
[Index(nameof(RunAt))]
internal sealed class Job
{
    public long Id { get; set; }

    /// <summary>The job's .NET type as "Namespace.Type, Assembly", which picks its handler.</summary>
    [StringLength(500)] public string Type { get; set; } = string.Empty;

    [Column(TypeName = "jsonb")] public string Payload { get; set; } = string.Empty;

    public DateTimeOffset RunAt { get; set; }

    public int Attempts { get; set; }

    public string? LastError { get; set; }

    /// <summary>Set when the job ran out of attempts; it stays for someone to read the error and is never run again.</summary>
    public DateTimeOffset? FailedAt { get; set; }
}
