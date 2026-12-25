namespace Hasana.Server.Client.Browser;

/// <summary>What the check of Cloudflare Turnstile gave for the visitor, null when they did not pass it, whether the browser could reach it, and whether Cloudflare accepts the site key on this host, null when it did not say.</summary>
public sealed record RobotCheckAnswer(string? Token, bool IsReached, bool? IsSiteKeyAccepted = null);
