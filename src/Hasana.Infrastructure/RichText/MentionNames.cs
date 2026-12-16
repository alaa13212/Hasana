using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.RichText;

/// <summary>What a text shows for each Hasana link: the items it names, and the marks for the private ones.</summary>
internal readonly record struct MentionNames(IReadOnlyDictionary<MentionLink, LinkedItem> Items, MentionMarks Marks);
