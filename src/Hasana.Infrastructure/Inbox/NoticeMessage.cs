using Hasana.Domain.Localisation;

namespace Hasana.Infrastructure.Inbox;

/// <summary>
///     What a Notice channel sends for one or more Inbox items, in their recipient's <paramref name="Language" />: the <paramref name="Sentence" />, the start of the
///     <paramref name="Words" /> somebody wrote, empty for none, and the ids of the items in the Inbox, the one it opens with first.
/// </summary>
internal sealed record NoticeMessage(Language Language, string Sentence, string Words, IReadOnlyList<long> ItemIds)
{
    /// <summary>What tells how many more notices about the task the message stands for; empty for none.</summary>
    public string More { get; init; } = string.Empty;

    /// <summary>Whether the sentence counts the items, each about a task of its own, and names none.</summary>
    public bool IsCount { get; init; }

    /// <summary>Whether the items show as one Inbox group.</summary>
    public bool IsInboxGroup { get; init; }
}
