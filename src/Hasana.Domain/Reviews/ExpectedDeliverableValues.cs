namespace Hasana.Domain.Reviews;

/// <summary>What whoever adds an Expected deliverable sets on it.</summary>
/// <param name="KindId">The id of the kind expected; null for none.</param>
/// <param name="Approver">Who is to approve it; null for nobody.</param>
public sealed record ExpectedDeliverableValues(long? KindId, string Name, string Note, ExpectedApprover? Approver)
{
    /// <summary>What a new Expected deliverable takes over: the same, its kind being the one that <paramref name="countingIds" /> give for it, if any.</summary>
    public ExpectedDeliverableValues Renewed(IReadOnlyDictionary<long, long> countingIds) => KindId is { } kindId && countingIds.TryGetValue(kindId, out long countingId) ? this with { KindId = countingId } : this;
}
