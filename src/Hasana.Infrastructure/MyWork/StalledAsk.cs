namespace Hasana.Infrastructure.MyWork;

/// <summary>A stalled deliverable or Decision request on an open task whose Author is deactivated, and one person who was told of the stall.</summary>
internal sealed class StalledAsk
{
    public required long TaskId { get; init; }

    /// <summary>The team the task is in, whose nearest leads have the move.</summary>
    public required long TeamId { get; init; }

    /// <summary>The id of the deliverable or Decision request.</summary>
    public required long ItemId { get; init; }

    public required long AuthorId { get; init; }

    public required DateTimeOffset AskedAt { get; init; }

    public required long ToldId { get; init; }

    /// <summary>Whether the person told may ask somebody else, which a reviewer of the Work review may not.</summary>
    public required bool CanAsk { get; init; }
}
