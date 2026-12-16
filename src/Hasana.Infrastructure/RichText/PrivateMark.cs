using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.RichText;

/// <summary>A single private-use character that stands in a text for a private item of one kind.</summary>
internal static class PrivateMark
{
    private const char FIRST = '\uE000';

    /// <summary>The mark of a private item of <paramref name="kind" />.</summary>
    public static char Of(MentionKind kind) => (char)(FIRST + (int)kind);

    /// <summary>Whether <paramref name="character" /> is the mark of a private item, and of which kind.</summary>
    public static bool TryKindOf(char character, out MentionKind kind)
    {
        int offset = character - FIRST;
        kind = (MentionKind)offset;
        return offset >= 0 && Enum.IsDefined(kind);
    }

    /// <summary><paramref name="text" /> without any character that looks like a mark, so that only the server writes them.</summary>
    public static string Strip(string text) => string.Concat(text.Where(character => !TryKindOf(character, out _)));
}
