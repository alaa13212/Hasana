using System.Globalization;
using System.Text;
using Hasana.Application.Activity;
using Hasana.Domain.Activity;
using Hasana.Domain.Comments;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;

namespace Hasana.Infrastructure.Activity;

/// <summary>Compares two descriptions into the lines of an inline diff, with unchanged stretches folded.</summary>
internal sealed class DescriptionDiffer(MentionMarks marks, CancellationToken cancellationToken)
{
    private const int MAX_WORD_DIFF_LENGTH = 100_000;
    private const int CONTEXT_LINES = 2;
    private const int MIN_FOLDED_LINES = 2;
    private const char NEW_LINE = '\n';
    private const string NEW_LINE_WORD = "\n";

    private readonly Vocabulary _lineVocabulary = new();
    private bool _isInName;

    /// <summary>What <paramref name="revision" /> added and removed, with the mentions in it named as they are now.</summary>
    public static async Task<DescriptionDiff> ChangesOfAsync(IDescriptionRevision revision, IRichText richText, CancellationToken cancellationToken) =>
        Compare(await richText.NameMentionsAsync(revision.Before, revision.After, cancellationToken), cancellationToken);

    /// <summary>
    ///     What turns the first of <paramref name="descriptions" /> into the second: whole lines for added or removed lines, and the words
    ///     inside lines that were rewritten, with the stretches of unchanged lines folded. A private item becomes a part of its own.
    /// </summary>
    public static DescriptionDiff Compare(NamedDescriptions descriptions, CancellationToken cancellationToken) =>
        new(Fold(Lines(descriptions, cancellationToken)).ToList());

    /// <summary>
    ///     The lines of the comparison with none folded. The text of the unchanged and removed parts of the lines that are in both descriptions
    ///     or only in the first, joined by line breaks, is the first description; the unchanged and added parts of the lines that are in both or
    ///     only in the second make the second.
    /// </summary>
    public static List<DiffLine> Lines(NamedDescriptions descriptions, CancellationToken cancellationToken) =>
        new DescriptionDiffer(descriptions.Marks, cancellationToken).Between(descriptions.Before, descriptions.After);

    private static string[] LinesOf(string text)
    {
        string normal = text.Replace("\r\n", "\n").Replace('\r', NEW_LINE);
        return normal.Length == 0 ? [] : normal.Split(NEW_LINE);
    }

    private static IEnumerable<DiffLine> Fold(List<DiffLine> rows)
    {
        int position = 0;
        while (position < rows.Count)
        {
            if (!rows[position].IsUnchanged())
            {
                yield return rows[position++];
                continue;
            }

            int end = position;
            while (end < rows.Count && rows[end].IsUnchanged())
                end++;

            int before = position == 0 ? 0 : CONTEXT_LINES;
            int after = end == rows.Count ? 0 : CONTEXT_LINES;
            int folded = end - position - before - after;
            if (folded < MIN_FOLDED_LINES)
            {
                for (; position < end; position++)
                    yield return rows[position];

                continue;
            }

            for (int index = 0; index < before; index++)
                yield return rows[position + index];

            yield return DiffLine.Folding(rows.GetRange(position + before, folded));
            for (int index = end - after; index < end; index++)
                yield return rows[index];

            position = end;
        }
    }

    private static Element ElementAt(string text, int index)
    {
        Rune.DecodeFromUtf16(text.AsSpan(index), out Rune rune, out _);
        int length = StringInfo.GetNextTextElementLength(text.AsSpan(index));
        if (rune.Value == NEW_LINE)
            return new Element(TokenClass.NewLine, 1);

        if (Rune.IsWhiteSpace(rune))
            return new Element(TokenClass.Space, length);

        return new Element(Rune.GetUnicodeCategory(rune) switch
        {
            UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter
                or UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark
                or UnicodeCategory.DecimalDigitNumber or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber => TokenClass.Word,
            _ => TokenClass.Other,
        }, length);
    }

    private static int[] Tokens(string text, Vocabulary vocabulary)
    {
        List<int> tokens = new();
        int index = 0;
        while (index < text.Length)
        {
            int length = TokenLength(text, index);
            tokens.Add(vocabulary.IdOf(text.Substring(index, length)));
            index += length;
        }

        return tokens.ToArray();
    }

    private static int TokenLength(string text, int start)
    {
        Element first = ElementAt(text, start);
        if (first.Class is TokenClass.NewLine or TokenClass.Other)
            return first.Length;

        int end = start + first.Length;
        while (end < text.Length && ElementAt(text, end) is var next && next.Class == first.Class)
            end += next.Length;

        return end - start;
    }

    private List<DiffLine> Between(string before, string after)
    {
        string[] oldLines = LinesOf(before);
        string[] newLines = LinesOf(after);
        IReadOnlyList<ListEdit> script = _lineVocabulary.IdsOf(oldLines).EditsTo(_lineVocabulary.IdsOf(newLines), cancellationToken);
        List<DiffLine> rows = new();
        int position = 0;
        while (position < script.Count)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (script[position].Kind == ListEditKind.Keep)
            {
                rows.Add(Whole(DiffKind.Same, oldLines[script[position++].Index]));
                continue;
            }

            int end = position;
            while (end < script.Count && script[end].Kind != ListEditKind.Keep)
                end++;

            List<ListEdit> hunk = script.Skip(position).Take(end - position).ToList();
            rows.AddRange(Hunk(new Rewrite(hunk.Where(edit => edit.Kind == ListEditKind.Remove).Select(edit => oldLines[edit.Index]).ToList(),
                hunk.Where(edit => edit.Kind == ListEditKind.Add).Select(edit => newLines[edit.Index]).ToList())));
            position = end;
        }

        return rows;
    }

    private DiffLine Whole(DiffKind kind, string line)
    {
        _isInName = false;
        return DiffLine.Of(kind, Parts(kind, line));
    }

    private IEnumerable<DiffLine> Hunk(Rewrite rewrite)
    {
        if (rewrite.Removed.Count == 0 || rewrite.Added.Count == 0)
            return Wholly(rewrite);

        string oldText = string.Join(NEW_LINE, rewrite.Removed);
        string newText = string.Join(NEW_LINE, rewrite.Added);
        if (oldText.Length > MAX_WORD_DIFF_LENGTH || newText.Length > MAX_WORD_DIFF_LENGTH)
            return Wholly(rewrite);

        Vocabulary words = new();
        int[] oldWords = Tokens(oldText, words);
        int[] newWords = Tokens(newText, words);
        IReadOnlyList<ListEdit> script = oldWords.EditsTo(newWords, cancellationToken);
        if (script.Count(edit => edit.Kind != ListEditKind.Keep) >= oldWords.Length + newWords.Length)
            return Wholly(rewrite);

        RowBuilder rows = new(this);
        foreach (ListEdit edit in script)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string word = words[edit.Kind == ListEditKind.Add ? newWords[edit.Index] : oldWords[edit.Index]];
            DiffKind kind = edit.Kind switch { ListEditKind.Add => DiffKind.Added, ListEditKind.Remove => DiffKind.Removed, _ => DiffKind.Same };
            if (word == NEW_LINE_WORD && kind == DiffKind.Same)
                rows.EndRow();
            else
                rows.Add(kind, word);
        }

        return rows.Finish();
    }

    private IEnumerable<DiffLine> Wholly(Rewrite rewrite) =>
        rewrite.Removed.Select(line => Whole(DiffKind.Removed, line)).Concat(rewrite.Added.Select(line => Whole(DiffKind.Added, line)));

    private List<DiffPart> Parts(DiffKind kind, string text)
    {
        List<DiffPart> parts = new();
        int start = 0;
        int index = 0;
        foreach (Rune rune in text.EnumerateRunes())
        {
            bool isMark = marks.TryKindOf(rune, out MentionKind markKind);
            bool isNameEdge = marks.IsNameStart(rune) || marks.IsNameEnd(rune);
            if (isMark || isNameEdge)
            {
                if (index > start)
                    parts.Add(Shown(kind, text[start..index]));

                if (isMark)
                    parts.Add(DiffPart.OfPrivate(kind, markKind));
                else
                    _isInName = marks.IsNameStart(rune);

                start = index + rune.Utf16SequenceLength;
            }

            index += rune.Utf16SequenceLength;
        }

        if (start < text.Length)
            parts.Add(Shown(kind, text[start..]));

        return parts;
    }

    /// <summary>The piece of <paramref name="text" />, a name while the text read is inside one.</summary>
    private DiffPart Shown(DiffKind kind, string text) => _isInName ? DiffPart.OfName(kind, text) : DiffPart.OfText(kind, text);

    /// <summary>The first text element of a stretch of text, with what kind of word it belongs to and how long it is.</summary>
    private readonly record struct Element(TokenClass Class, int Length);

    /// <summary>The lines of a stretch of the old text that the new text replaced, and the lines it replaced them with.</summary>
    private readonly record struct Rewrite(List<string> Removed, List<string> Added);

    /// <summary>The lines of a rewritten stretch, built from its words.</summary>
    private sealed class RowBuilder(DescriptionDiffer differ)
    {
        private readonly List<DiffLine> _rows = new();
        private readonly List<DiffPart> _parts = new();
        private readonly StringBuilder _text = new();
        private DiffKind _kind;

        public void Add(DiffKind kind, string text)
        {
            if (_text.Length > 0 && kind != _kind)
                EndPart();

            _kind = kind;
            _text.Append(text);
        }

        public void EndRow()
        {
            EndPart();
            _rows.Add(DiffLine.Of(DiffKind.Same, _parts.ToList()));
            _parts.Clear();
            differ._isInName = false;
        }

        public List<DiffLine> Finish()
        {
            EndRow();
            return _rows;
        }

        private void EndPart()
        {
            if (_text.Length == 0)
                return;

            _parts.AddRange(differ.Parts(_kind, _text.ToString()));
            _text.Clear();
        }
    }

    private enum TokenClass
    {
        Word,

        Space,

        NewLine,

        Other,
    }

    /// <summary>Numbers each different text once.</summary>
    private sealed class Vocabulary
    {
        private readonly Dictionary<string, int> _ids = new();
        private readonly List<string> _texts = new();

        public string this[int id] => _texts[id];

        public int[] IdsOf(string[] texts) => texts.Select(IdOf).ToArray();

        public int IdOf(string text)
        {
            if (_ids.TryGetValue(text, out int id))
                return id;

            _ids[text] = _texts.Count;
            _texts.Add(text);
            return _texts.Count - 1;
        }
    }
}
