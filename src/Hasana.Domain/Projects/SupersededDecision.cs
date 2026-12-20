using Hasana.Domain.Reviews;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Projects;

/// <summary>
///     An earlier decision a Recorded decision supersedes: another Recorded decision or a task's decided Decision request, exactly one of
///     which is set. The earlier one is superseded while the Recorded decision superseding it is not withdrawn.
/// </summary>
[Index(nameof(DecisionId))]
[Index(nameof(EarlierDecisionId))]
[Index(nameof(RequestId))]
public sealed class SupersededDecision : IWorkRecord
{
    public long Id { get; set; }

    /// <summary>The id of the Recorded decision that supersedes.</summary>
    public long DecisionId { get; set; }

    /// <summary>The id of the Recorded decision superseded; null for a task's Decision.</summary>
    public long? EarlierDecisionId { get; set; }

    /// <summary>The id of the decided Decision request superseded; null for a Recorded decision.</summary>
    public long? RequestId { get; set; }

    public RecordedDecision Decision { get; set; } = null!;

    public RecordedDecision? EarlierDecision { get; set; }

    public DecisionRequest? Request { get; set; }
}
