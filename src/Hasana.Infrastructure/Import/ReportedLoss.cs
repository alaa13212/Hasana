using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Import;

/// <summary>Something Asana held that does not arrive as it was, with its name and its day in Asana where it has them.</summary>
internal readonly record struct ReportedLoss(ImportReportKind Kind, string? Subject = null, DateOnly? Date = null)
{
    /// <summary>The Asana id of what was lost or changed, for a milestone made a task.</summary>
    public string? Gid { get; init; }

    /// <summary>The name of the task the subject waits on, for a dropped dependency.</summary>
    public string? WaitsOn { get; init; }

    /// <summary>The figure the goal arrived at, for one that lost some of what it counted; null for nowhere.</summary>
    public string? Figure { get; init; }
}
