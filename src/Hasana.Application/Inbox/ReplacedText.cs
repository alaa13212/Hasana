using Hasana.Application.Activity;

namespace Hasana.Application.Inbox;

/// <summary>What became of a description somebody else replaced: the words of the Inbox item that tells of it, when it was told, and what the change added and removed.</summary>
public sealed record ReplacedText(string Text, DateTimeOffset At, DescriptionDiff Changes)
{
    /// <summary>What <paramref name="item" /> tells of <paramref name="changes" />.</summary>
    public static ReplacedText From(InboxItemView item, DescriptionDiff changes) => new(item.Text, item.At, changes);
}
