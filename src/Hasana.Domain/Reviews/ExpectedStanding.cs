namespace Hasana.Domain.Reviews;

/// <summary>How an Expected deliverable stood before a change, and as which Deliverable; null for none.</summary>
public readonly record struct ExpectedStanding(ExpectedDeliverable Item, ExpectedState State, Deliverable? Deliverable)
{
    /// <summary>How <paramref name="item" /> stands now.</summary>
    public static ExpectedStanding Of(ExpectedDeliverable item) => new(item, item.State, item.Deliverable);
}
