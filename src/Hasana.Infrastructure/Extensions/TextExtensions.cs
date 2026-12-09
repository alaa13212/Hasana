namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for plain text.</summary>
internal static class TextExtensions
{
    /// <summary><paramref name="text" />, cut to its first <paramref name="maxLength" /> characters and trimmed when longer.</summary>
    public static string CutTo(this string text, int maxLength) => text.Length > maxLength ? text[..maxLength].Trim() : text;
}
