namespace Hasana.Infrastructure.Shifting;

/// <summary>The tasks a change moves or links, and whether it may move one of them later, which only a fresh read of them answers.</summary>
internal sealed record ShiftRoots(long[] TaskIds, Func<Task<bool>> MayPushLater);
