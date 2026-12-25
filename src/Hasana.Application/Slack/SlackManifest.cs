namespace Hasana.Application.Slack;

/// <summary>What Slack makes the install's app from, as JSON, and the address that opens Slack with it filled in.</summary>
public sealed record SlackManifest(string Json, string CreateAddress);
