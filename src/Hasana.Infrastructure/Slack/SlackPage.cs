namespace Hasana.Infrastructure.Slack;

/// <summary>Which page of a list Slack is asked for: the one after <paramref name="Cursor" />, null for the first, of the channel with <paramref name="ChannelId" /> when the list is a channel's, and from <paramref name="Since" /> on when it is of messages.</summary>
internal readonly record struct SlackPage(string? Cursor, string? ChannelId = null, DateTimeOffset? Since = null);
