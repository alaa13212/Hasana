namespace Hasana.Infrastructure.Slack;

/// <summary>The channel with <paramref name="ChannelId" /> from <paramref name="Since" /> on.</summary>
internal readonly record struct SlackChannelSince(string ChannelId, DateTimeOffset Since);
