namespace Hasana.Infrastructure.Slack;

/// <summary>A message for the account or channel with <paramref name="ReceiverId" />: its text, written as Slack reads it, or a table that the text stands for where Slack shows none.</summary>
internal readonly record struct SlackPost(string ReceiverId, string Text, SlackTable? Table = null);
