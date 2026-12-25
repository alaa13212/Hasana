namespace Hasana.Infrastructure.Slack;

/// <summary>The client ID and secret of the organisation's Slack app.</summary>
internal readonly record struct SlackApp(string ClientId, string Secret);
