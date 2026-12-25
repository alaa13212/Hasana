namespace Hasana.Server.Client.Browser;

/// <summary>What the check of Cloudflare Turnstile gave for the visitor, null when they did not pass it, and whether the browser could reach it.</summary>
public sealed record RobotCheckAnswer(string? Token, bool IsReached);
