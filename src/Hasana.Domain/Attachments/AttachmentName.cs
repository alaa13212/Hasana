using System.Globalization;

namespace Hasana.Domain.Attachments;

/// <summary>The name a file keeps, made from the one it was uploaded with.</summary>
public static class AttachmentName
{
    private const string FALLBACK = "attachment";

    private static readonly char[] SEPARATORS = ['/', '\\'];

    /// <summary>
    ///     <paramref name="name" /> without folders, control characters and marks that reverse the reading order, cut to the longest
    ///     name kept with its extension.
    /// </summary>
    public static string Clean(string name)
    {
        string last = name[(name.LastIndexOfAny(SEPARATORS) + 1)..];
        string clean = new string(last.Where(IsKept).ToArray()).Trim().TrimEnd('.');
        if (clean.Length == 0)
            return FALLBACK;

        if (clean.Length <= Attachment.MAX_NAME_LENGTH)
            return clean;

        string extension = Path.GetExtension(clean);
        if (extension.Length >= Attachment.MAX_NAME_LENGTH)
            extension = string.Empty;

        return WithEnding(clean, extension);
    }

    /// <summary><paramref name="name" /> with <paramref name="ending" /> after it, cut before the ending to the longest name kept.</summary>
    public static string WithEnding(string name, string ending)
    {
        int length = Math.Min(name.Length, Attachment.MAX_NAME_LENGTH - ending.Length);
        if (length < name.Length && char.IsHighSurrogate(name[length - 1]))
            length--;

        return name[..length] + ending;
    }

    private static bool IsKept(char character) =>
        !char.IsControl(character) && (char.GetUnicodeCategory(character) != UnicodeCategory.Format || character is '\u200C' or '\u200D');
}
