namespace Hasana.Infrastructure.Slack;

/// <summary>A message for the account or channel with <paramref name="ReceiverId" />: its text, written as Slack reads it, or a table that the text stands for where Slack shows none.</summary>
internal readonly record struct SlackPost(string ReceiverId, string Text, SlackTable? Table = null)
{
    /// <summary>The most characters Slack takes in one paragraph above a table.</summary>
    public const int MAX_PARAGRAPH_LENGTH = 3_000;

    /// <summary>The paragraphs above the table, written as Slack reads them.</summary>
    public IReadOnlyList<string> Opening { get; init; } = [];
}
