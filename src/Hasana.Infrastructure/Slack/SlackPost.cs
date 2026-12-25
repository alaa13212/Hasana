namespace Hasana.Infrastructure.Slack;

/// <summary>A message, written as Slack reads it, for the account with <paramref name="SlackUserId" />.</summary>
internal readonly record struct SlackPost(string SlackUserId, string Text);
