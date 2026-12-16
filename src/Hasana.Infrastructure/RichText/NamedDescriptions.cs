namespace Hasana.Infrastructure.RichText;

/// <summary>Two texts as written, with every <c>hasana:</c> link named, and the marks that stand for the private items in both.</summary>
internal readonly record struct NamedDescriptions(string Before, string After, MentionMarks Marks);
