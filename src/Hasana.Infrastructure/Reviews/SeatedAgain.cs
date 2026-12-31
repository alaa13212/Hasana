namespace Hasana.Infrastructure.Reviews;

/// <summary>The people a next round is asked of, those required on it among them, and the team that routes it, null for none.</summary>
internal readonly record struct SeatedAgain(IReadOnlyList<long> PersonIds, IReadOnlyList<long> RequiredIds, long? TeamId)
{
    /// <summary>How many are asked, the team as one.</summary>
    public int Count => PersonIds.Count + (TeamId is null ? 0 : 1);
}
