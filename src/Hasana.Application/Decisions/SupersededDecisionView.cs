namespace Hasana.Application.Decisions;

/// <summary>
///     An earlier decision a Recorded decision supersedes, as the reader sees it: a Recorded decision by what it decided, or a task's
///     Decision by its question and task; every part is null for a task's Decision on a task the reader may not read.
/// </summary>
public sealed record SupersededDecisionView(long? RecordedDecisionId, long? RequestId, string? What, long? TaskId = null, string? TaskName = null)
{
    /// <summary>A task's Decision on a task the reader may not read.</summary>
    public static SupersededDecisionView Private { get; } = new(null, null, null);

    /// <summary>Whether the reader may not read the task whose Decision it is.</summary>
    public bool IsPrivate => What is null;
}
