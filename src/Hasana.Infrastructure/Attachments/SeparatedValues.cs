using System.Text;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Reads the rows of a CSV or TSV file.</summary>
internal static class SeparatedValues
{
    private const char QUOTE = '"';
    private const char COMMA = ',';

    /// <summary>How many rows tell the separator.</summary>
    private const int SAMPLE_ROWS = 20;

    /// <summary>How much of the text tells the separator.</summary>
    private const int SAMPLE_LENGTH = 64 * 1024;

    /// <summary>The separators a file may use, the likelier first when two would do.</summary>
    private static readonly char[] SEPARATORS = ['\t', ';', COMMA];

    /// <summary>The first <paramref name="limit" /> rows of <paramref name="text" /> that hold anything, split at the separator it uses.</summary>
    public static IReadOnlyList<IReadOnlyList<string>> Read(string text, int limit) => Rows(text, SeparatorOf(text)).Take(limit).ToList();

    /// <summary>The separator that splits every one of the first rows of <paramref name="text" /> into the most values; the comma when none does.</summary>
    private static char SeparatorOf(string text)
    {
        string sample = text[..Math.Min(text.Length, SAMPLE_LENGTH)];
        char best = COMMA;
        int most = 1;
        foreach (char separator in SEPARATORS)
        {
            int fewest = Rows(sample, separator).Take(SAMPLE_ROWS).Select(row => row.Count).DefaultIfEmpty(0).Min();
            if (fewest <= most)
                continue;

            most = fewest;
            best = separator;
        }

        return best;
    }

    private static IEnumerable<IReadOnlyList<string>> Rows(string text, char separator)
    {
        List<string> row = new();
        StringBuilder value = new();
        bool isQuoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char character = text[i];
            if (isQuoted)
            {
                if (character != QUOTE)
                    value.Append(character);
                else if (i + 1 < text.Length && text[i + 1] == QUOTE)
                    value.Append(text[++i]);
                else
                    isQuoted = false;
            }
            else if (character == QUOTE && value.Length == 0)
                isQuoted = true;
            else if (character == separator)
                EndValue(row, value);
            else if (character is '\n' or '\r')
            {
                EndValue(row, value);
                if (HoldsAnything(row))
                    yield return row;

                row = new List<string>();
            }
            else
                value.Append(character);
        }

        EndValue(row, value);
        if (HoldsAnything(row))
            yield return row;
    }

    private static void EndValue(List<string> row, StringBuilder value)
    {
        row.Add(value.ToString());
        value.Clear();
    }

    private static bool HoldsAnything(List<string> row) => row.Count > 1 || row[0].Length > 0;
}
