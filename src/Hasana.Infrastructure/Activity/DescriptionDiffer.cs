using System.Text.RegularExpressions;
using Hasana.Application.Activity;
using Hasana.Domain.Comments;
using Hasana.Infrastructure.RichText;

namespace Hasana.Infrastructure.Activity;

/// <summary>Compares two descriptions into the lines of an inline diff, with unchanged stretches left out.</summary>
internal static class DescriptionDiffer
{
    private const int MAX_LINE_EDITS = 1_000;
    private const int MAX_WORD_EDITS = 1_000;
    private const int CONTEXT_LINES = 2;
    private const int MIN_HIDDEN_LINES = 2;
    private const string NEW_LINE = "\n";

    private static readonly Regex WORDS = new(@"\n|[^\S\n]+|[\p{L}\p{M}\p{N}]+|[^\p{L}\p{M}\p{N}\s]", RegexOptions.Compiled);

    /// <summary>
    ///     What turns <paramref name="before" /> into <paramref name="after" />: whole lines for added or removed lines, and the words
    ///     inside lines that were rewritten. A <see cref="PrivateMark" /> in either becomes a part of its own.
    /// </summary>
    public static DescriptionDiff Compare(string before, string after)
    {
        string[] oldLines = LinesOf(before);
        string[] newLines = LinesOf(after);
        IReadOnlyList<Edit> script = EditScript.Between(new EditSearch<string>(oldLines, newLines, MAX_LINE_EDITS));
        List<List<DiffPart>> rows = new();
        int position = 0;
        while (position < script.Count)
        {
            if (script[position].Kind == EditKind.Keep)
            {
                rows.Add(TextOf(DiffKind.Same, oldLines[script[position].Index]));
                position++;
                continue;
            }

            int end = position;
            while (end < script.Count && script[end].Kind != EditKind.Keep)
                end++;

            List<Edit> hunk = script.Skip(position).Take(end - position).ToList();
            rows.AddRange(Hunk(hunk.Where(edit => edit.Kind == EditKind.Remove).Select(edit => oldLines[edit.Index]).ToList(),
                hunk.Where(edit => edit.Kind == EditKind.Add).Select(edit => newLines[edit.Index]).ToList()));
            position = end;
        }

        return new DescriptionDiff(Collapse(rows).Select(Split).ToList());
    }

    private static string[] LinesOf(string text)
    {
        string normal = text.Replace("\r\n", NEW_LINE).Replace('\r', '\n');
        return normal.Length == 0 ? [] : normal.Split('\n');
    }

    private static List<DiffPart> TextOf(DiffKind kind, string line) => line.Length == 0 ? [] : [new DiffPart(kind, line)];

    private static IEnumerable<List<DiffPart>> Hunk(List<string> removed, List<string> added)
    {
        if (removed.Count == 0)
            return added.Select(line => TextOf(DiffKind.Added, line));

        if (added.Count == 0)
            return removed.Select(line => TextOf(DiffKind.Removed, line));

        return Words(new Rewrite(removed, added));
    }

    private static IEnumerable<List<DiffPart>> Words(Rewrite rewrite)
    {
        string[] oldWords = WORDS.Matches(string.Join(NEW_LINE, rewrite.Removed)).Select(match => match.Value).ToArray();
        string[] newWords = WORDS.Matches(string.Join(NEW_LINE, rewrite.Added)).Select(match => match.Value).ToArray();
        IReadOnlyList<Edit> script = EditScript.Between(new EditSearch<string>(oldWords, newWords, MAX_WORD_EDITS));
        if (script.Count(edit => edit.Kind != EditKind.Keep) >= oldWords.Length + newWords.Length)
            return rewrite.Removed.Select(line => TextOf(DiffKind.Removed, line)).Concat(rewrite.Added.Select(line => TextOf(DiffKind.Added, line)));

        List<List<DiffPart>> rows = [[]];
        foreach (Edit edit in script)
        {
            string word = edit.Kind == EditKind.Add ? newWords[edit.Index] : oldWords[edit.Index];
            DiffKind kind = edit.Kind switch { EditKind.Add => DiffKind.Added, EditKind.Remove => DiffKind.Removed, _ => DiffKind.Same };
            if (word != NEW_LINE)
                Append(rows[^1], new DiffPart(kind, word));
            else if (kind != DiffKind.Removed)
                rows.Add([]);
        }

        return rows;
    }

    private static void Append(List<DiffPart> row, DiffPart part)
    {
        if (row.Count > 0 && row[^1].Kind == part.Kind)
            row[^1] = row[^1] with { Text = row[^1].Text + part.Text };
        else
            row.Add(part);
    }

    private static bool IsUnchanged(List<DiffPart> row) => row.All(part => part.Kind == DiffKind.Same);

    private static IEnumerable<DiffLine> Collapse(List<List<DiffPart>> rows)
    {
        int position = 0;
        while (position < rows.Count)
        {
            if (!IsUnchanged(rows[position]))
            {
                yield return new DiffLine(rows[position++]);
                continue;
            }

            int end = position;
            while (end < rows.Count && IsUnchanged(rows[end]))
                end++;

            bool isFirst = position == 0;
            bool isLast = end == rows.Count;
            int before = isFirst ? 0 : CONTEXT_LINES;
            int after = isLast ? 0 : CONTEXT_LINES;
            int hidden = end - position - before - after;
            if (hidden < MIN_HIDDEN_LINES)
            {
                for (; position < end; position++)
                    yield return new DiffLine(rows[position]);

                continue;
            }

            for (int index = 0; index < before; index++)
                yield return new DiffLine(rows[position + index]);

            yield return new DiffLine([], hidden);
            for (int index = end - after; index < end; index++)
                yield return new DiffLine(rows[index]);

            position = end;
        }
    }

    private static DiffLine Split(DiffLine line) =>
        line with { Parts = line.Parts.SelectMany(SplitAtMarks).ToList() };

    private static IEnumerable<DiffPart> SplitAtMarks(DiffPart part)
    {
        int start = 0;
        for (int index = 0; index < part.Text.Length; index++)
        {
            if (!PrivateMark.TryKindOf(part.Text[index], out MentionKind kind))
                continue;

            if (index > start)
                yield return part with { Text = part.Text[start..index] };

            yield return part with { Text = string.Empty, PrivateKind = kind };
            start = index + 1;
        }

        if (start < part.Text.Length)
            yield return part with { Text = part.Text[start..] };
    }

    /// <summary>The lines of a stretch of the old text that the new text replaced, and the lines it replaced them with.</summary>
    private readonly record struct Rewrite(List<string> Removed, List<string> Added);
}
