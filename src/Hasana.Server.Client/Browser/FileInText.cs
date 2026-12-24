namespace Hasana.Server.Client.Browser;

/// <summary>What stands in a text for the file offered as <paramref name="Key" />, as Markdown; null for nothing.</summary>
public sealed record FileInText(string Key, string? Markdown);
