using System.Text;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Reads the bytes of a text file whose encoding nobody named.</summary>
internal static class TextBytesExtensions
{
    private const int WINDOWS_ARABIC = 1256;

    private static readonly Encoding STRICT_UTF8 = new UTF8Encoding(false, throwOnInvalidBytes: true);
    private static readonly Encoding ARABIC = CodePagesEncodingProvider.Instance.GetEncoding(WINDOWS_ARABIC)!;

    /// <summary>The encodings that a mark at the start of a file names, the longer marks first.</summary>
    private static readonly Encoding[] MARKED = [Encoding.UTF8, Encoding.Unicode, Encoding.BigEndianUnicode];

    /// <summary>The text of <paramref name="content" />, read as UTF-8, as UTF-16 or else as Windows Arabic; null when it holds no text.</summary>
    public static string? ToText(this byte[] content)
    {
        foreach (Encoding encoding in MARKED)
        {
            if (content.AsSpan().StartsWith(encoding.Preamble))
                return encoding.GetString(content.AsSpan(encoding.Preamble.Length)).NullIfBinary();
        }

        if (content.Contains((byte)0))
            return content.ReadUtf16().NullIfBinary();

        try
        {
            return STRICT_UTF8.GetString(content);
        }
        catch (DecoderFallbackException)
        {
            return ARABIC.GetString(content);
        }
    }

    /// <summary>The text of UTF-16 without a mark, whose spaces and line ends have their empty byte second when it is little-endian.</summary>
    private static string ReadUtf16(this byte[] content)
    {
        int second = 0;
        int all = 0;
        for (int i = 0; i < content.Length; i++)
        {
            if (content[i] != 0)
                continue;

            all++;
            second += i % 2;
        }

        return (second * 2 >= all ? Encoding.Unicode : Encoding.BigEndianUnicode).GetString(content);
    }

    private static string? NullIfBinary(this string text) => text.Contains('\0') ? null : text;
}
