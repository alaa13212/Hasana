using Hasana.Domain.Reviews;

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

    /// <summary>What tells it apart from the other decisions a Recorded decision may supersede; unused for a private one.</summary>
    public EarlierDecisionKey Key => RecordedDecisionId is { } id ? EarlierDecisionKey.OfDecision(id) : EarlierDecisionKey.OfRequest(RequestId ?? 0);

    /// <summary>The view of the Recorded decision with <paramref name="id" />, which decided <paramref name="what" />.</summary>
    public static SupersededDecisionView OfDecision(long id, string what) => new(id, null, what);

    /// <summary>The view of the Decision of <paramref name="request" />, read with its rounds and task, on a task the reader may read.</summary>
    public static SupersededDecisionView From(DecisionRequest request) => new(null, request.Id, request.CurrentRound.Question, request.TaskId, request.Task.Name);

    /// <summary>The view of a decision as the Decisions tab lists it: a task's Decision or a Recorded decision.</summary>
    public static SupersededDecisionView From(ProjectDecisionEntry entry) =>
        entry.Asked is { } asked ? new(null, asked.RequestId, asked.Question, asked.TaskId, asked.TaskName) : OfDecision(entry.Recorded!.Id, entry.Recorded.What);

    /// <summary>The decision with <paramref name="key" /> picked before its name was read, shown without one.</summary>
    public static SupersededDecisionView Unnamed(EarlierDecisionKey key) => key.IsRequest ? new(null, key.Id, string.Empty) : new(key.Id, null, string.Empty);
}
