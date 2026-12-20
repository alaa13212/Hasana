namespace Hasana.Application.Decisions;

/// <summary>One page of a Recorded decision's history, newest first.</summary>
/// <param name="HasMore">Whether earlier entries come after <paramref name="Items" />.</param>
public sealed record RecordedDecisionHistory(IReadOnlyList<RecordedDecisionChangeView> Items, bool HasMore)
{
    /// <summary>How many entries one page holds.</summary>
    public const int PAGE_SIZE = 20;
}
