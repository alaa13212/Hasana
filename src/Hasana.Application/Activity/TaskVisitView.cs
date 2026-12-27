namespace Hasana.Application.Activity;

/// <summary>How much of a task's activity a person had seen before.</summary>
/// <param name="SeenUntil">When the latest entry they had seen was made; null for a task they never opened.</param>
public sealed record TaskVisitView(DateTimeOffset? SeenUntil)
{
    /// <summary>What is told of a task the caller never opened.</summary>
    public static readonly TaskVisitView NONE = new(null as DateTimeOffset?);

    /// <summary>The view of what was seen until <paramref name="seenUntil" />; null for a task never opened.</summary>
    public static TaskVisitView Of(DateTimeOffset? seenUntil) => new(seenUntil);
}
