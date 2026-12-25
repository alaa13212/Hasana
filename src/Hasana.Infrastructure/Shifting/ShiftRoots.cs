namespace Hasana.Infrastructure.Shifting;

/// <summary>The tasks a change moves or links, and which of them it may move later, which only a fresh read of them answers.</summary>
internal sealed record ShiftRoots(long[] TaskIds, Func<Task<long[]>> FindPushedLater)
{
    /// <summary>The roots of a change that may move every one of them later, or none.</summary>
    public ShiftRoots(long[] taskIds, Func<Task<bool>> mayPushLater)
        : this(taskIds, async () => await mayPushLater() ? taskIds : [])
    {
    }
}
