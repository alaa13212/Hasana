using System.Linq.Expressions;
using Hasana.Domain.Extensions;

namespace Hasana.Domain.Reviews;

/// <summary>How many of the Expected deliverables of a task are delivered, out of those still needed.</summary>
public readonly record struct ExpectedProgress(int Delivered, int Needed)
{
    /// <summary>Whether an item counts, as <see cref="Of" /> counts it, for the database.</summary>
    public static readonly Expression<Func<ExpectedDeliverable, bool>> IS_NEEDED = item => item.State != ExpectedState.NotNeeded;

    /// <summary>Whether an item is delivered, as <see cref="Of" /> counts it, for the database.</summary>
    public static readonly Expression<Func<ExpectedDeliverable, bool>> IS_DELIVERED = item => item.State == ExpectedState.Delivered;

    /// <summary>Whether an item is needed and not delivered, for the database.</summary>
    public static readonly Expression<Func<ExpectedDeliverable, bool>> IS_MISSING = IS_NEEDED.And(IS_DELIVERED.Not());

    /// <summary>How many are needed and not delivered.</summary>
    public int Missing => Needed - Delivered;

    /// <summary>Whether nothing is missing, which holds for a list that is empty or of which nothing is needed too.</summary>
    public bool HasNothingMissing => Delivered == Needed;

    /// <summary>Whether something was handed over and nothing is missing; false for a list of which nothing is needed.</summary>
    public bool IsComplete => Delivered > 0 && HasNothingMissing;

    /// <summary>The progress of a list whose items stand as <paramref name="states" /> say.</summary>
    public static ExpectedProgress Of(IEnumerable<ExpectedState> states)
    {
        List<ExpectedState> needed = states.Where(state => state != ExpectedState.NotNeeded).ToList();
        return new ExpectedProgress(needed.Count(state => state == ExpectedState.Delivered), needed.Count);
    }
}
