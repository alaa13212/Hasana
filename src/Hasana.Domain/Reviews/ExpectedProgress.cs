namespace Hasana.Domain.Reviews;

/// <summary>How many of the Expected deliverables of a task are delivered, out of those still needed.</summary>
public readonly record struct ExpectedProgress(int Delivered, int Needed)
{
    /// <summary>Whether something was handed over and nothing is missing.</summary>
    public bool IsComplete => Delivered > 0 && Delivered == Needed;

    /// <summary>The progress of a list whose items stand as <paramref name="states" /> say.</summary>
    public static ExpectedProgress Of(IEnumerable<ExpectedState> states)
    {
        List<ExpectedState> needed = states.Where(state => state != ExpectedState.NotNeeded).ToList();
        return new ExpectedProgress(needed.Count(state => state == ExpectedState.Delivered), needed.Count);
    }
}
