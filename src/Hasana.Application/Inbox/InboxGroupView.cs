namespace Hasana.Application.Inbox;

/// <summary>An Inbox group as its row shows it: <c>Id</c> the id of its first item listed, <c>Count</c> how many tasks it tells of, <c>Text</c> its words in the page's language, else the recipient's saved one, and <c>Subject</c> the name of the project or team whose Rules made it, or of the Public form its Outside requests came through, as <c>Text</c> holds it, null for any other.</summary>
public sealed record InboxGroupView(long Id, int Count, string Text, string? Subject)
{
    /// <summary>The group of the listed items with <paramref name="itemIds" />, in <paramref name="words" />.</summary>
    public static InboxGroupView Of(IReadOnlyCollection<long> itemIds, InboxGroupWords words) => new(itemIds.Min(), itemIds.Count, words.Text, words.Subject);
}
