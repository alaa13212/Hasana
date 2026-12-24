namespace Hasana.Application.Mentions;

/// <summary>The item an address names; null when the caller may not read it or it does not exist.</summary>
public sealed record FoundMention(MentionedItem? Item);
