namespace Hasana.Application.Mentions;

/// <summary>An item a Mention names, with its current name and the path of the page that shows it; null for a person, and for a task on no page its reader may open.</summary>
public sealed record MentionedItem(string Name, string? Path);
