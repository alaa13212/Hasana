namespace Hasana.Infrastructure.Slack;

/// <summary>The code Slack gave for a sign-in, the address it sent the browser back to, and the app that asked.</summary>
internal sealed record SlackCode(string Code, string ReturnAddress, SlackApp App);
