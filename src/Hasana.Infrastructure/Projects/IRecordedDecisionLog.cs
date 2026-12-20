using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>Writes the history of Recorded decisions.</summary>
internal interface IRecordedDecisionLog
{
    /// <summary>Adds an entry of <paramref name="kind" /> for a change the caller makes to <paramref name="decision" /> now, saved with the next save, and returns it.</summary>
    RecordedDecisionChange Record(RecordedDecision decision, RecordedDecisionChangeKind kind);

    /// <summary>As <see cref="Record(RecordedDecision, RecordedDecisionChangeKind)" />, for the decision with <paramref name="decisionId" />.</summary>
    RecordedDecisionChange Record(long decisionId, RecordedDecisionChangeKind kind);
}
