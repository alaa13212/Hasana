using System.Text;

namespace Hasana.Cli.Extensions;

internal static class TextExtensions
{
    /// <summary>The text without the control characters a terminal acts on, but with its lines and tabs.</summary>
    public static string Printable(this string text) => string.Concat(text.Where(character => character is '\n' or '\t' || !char.IsControl(character)));

    /// <summary>The text with each line broken between words to at most <paramref name="width" /> characters, the rest indented as the line is; a longer word stays whole.</summary>
    public static string WrappedAt(this string text, int width) => string.Join('\n', text.ReplaceLineEndings("\n").Split('\n').Select(line => WrapLine(line, width)));

    private static string WrapLine(string line, int width)
    {
        if (line.Length <= width)
            return line;

        string indent = line[..^line.TrimStart().Length];
        StringBuilder wrapped = new(indent);
        int column = indent.Length;
        foreach (string word in line[indent.Length..].Split(' '))
        {
            if (column > indent.Length && column + 1 + word.Length > width)
            {
                wrapped.Append('\n').Append(indent);
                column = indent.Length;
            }
            else if (column > indent.Length)
            {
                wrapped.Append(' ');
                column++;
            }

            wrapped.Append(word);
            column += word.Length;
        }

        return wrapped.ToString();
    }
}
