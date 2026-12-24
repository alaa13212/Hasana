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

    /// <summary>The rows of <paramref name="text" /> that hold anything, split at the separator it uses; null when they are over <paramref name="limits" />.</summary>
    public static IReadOnlyList<IReadOnlyList<string>>? Read(string text, TableLimits limits, CancellationToken cancellationToken)
    {
        List<IReadOnlyList<string>> rows = new();
        int width = 0;
        foreach (IReadOnlyList<string> row in Rows(new Table(text, SeparatorOf(text)), limits.Cells))
        {
            cancellationToken.ThrowIfCancellationRequested();
            rows.Add(row);
            width = Math.Max(width, row.Count);
            if (rows.Count > limits.Rows || (long)width * rows.Count > limits.Cells)
                return null;
        }

        return rows;
    }

    /// <summary>
    ///     The separator that splits the most of the first rows of <paramref name="text" />, and of two that split as many the one that splits them
    ///     into the most values; the comma when none splits any.
    /// </summary>
    private static char SeparatorOf(string text)
    {
        string sample = text[..Math.Min(text.Length, SAMPLE_LENGTH)];
        char best = COMMA;
        (int Rows, int Values) most = (0, 0);
        foreach (char separator in SEPARATORS)
        {
            int[] split = Rows(new Table(sample, separator), SAMPLE_LENGTH).Take(SAMPLE_ROWS).Select(row => row.Count).Where(count => count > 1).ToArray();
            (int Rows, int Values) found = (split.Length, split.DefaultIfEmpty(0).Min());
            if (found.CompareTo(most) <= 0)
                continue;

            most = found;
            best = separator;
        }

        return best;
    }

    /// <summary>The rows of <paramref name="table" /> that hold anything, up to and with the first of more than <paramref name="maxValues" /> values, which is cut there.</summary>
    private static IEnumerable<IReadOnlyList<string>> Rows(Table table, int maxValues)
    {
        string text = table.Text;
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
            else if (character == table.Separator)
            {
                EndValue(row, value);
                if (row.Count <= maxValues)
                    continue;

                yield return row;
                yield break;
            }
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

    private readonly record struct Table(string Text, char Separator);
}
