using Hasana.Domain.Reviews;

namespace Hasana.Domain.Rules;

/// <summary>What an action of a <see cref="Rule" /> adds to the Expected deliverables of a task, the same as another when it holds the same items in the same order.</summary>
public sealed record RuleExpected(IReadOnlyList<ExpectedDeliverableValues> Items)
{
    /// <summary>The most items one action adds.</summary>
    public const int MAX_COUNT = ExpectedDeliverable.MAX_PER_TASK;

    /// <summary>Whether there is an item, there are not too many and each has a name or a kind.</summary>
    public bool IsComplete => Items.Count is > 0 and <= MAX_COUNT && Items.All(item => item is not { KindId: null, Name.Length: 0 });

    public bool Equals(RuleExpected? other) => other is not null && Items.SequenceEqual(other.Items);

    public override int GetHashCode() => Items.Aggregate(0, HashCode.Combine);

    /// <summary>The <paramref name="items" />; null for none.</summary>
    public static RuleExpected? Of(IEnumerable<ExpectedDeliverableValues> items) => items.ToArray() is { Length: > 0 } expected ? new RuleExpected(expected) : null;
}
