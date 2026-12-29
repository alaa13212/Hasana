using System.Text;
using System.Text.RegularExpressions;
using Hasana.Application.Extensions;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Extensions;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Hasana.Infrastructure.Import;

/// <summary>A line of a rich text, written as Markdown that reads as it was formatted, or with less emphasis where Markdown cannot say it.</summary>
internal sealed partial class FormattedLine
{
    /// <summary>What each emphasis is written with, the outer one first.</summary>
    private static readonly (Emphasis Emphasis, string Mark)[] MARKS = [(Emphasis.Bold, "**"), (Emphasis.Italic, "*"), (Emphasis.Strikethrough, "~~")];

    /// <summary>The emphasis to keep, the first that Markdown can say.</summary>
    private static readonly Emphasis[] KEPT = [Emphasis.Bold | Emphasis.Italic | Emphasis.Strikethrough, Emphasis.Bold | Emphasis.Strikethrough, Emphasis.Bold];

    private readonly List<FormattedPart> _parts = new();

    /// <summary>Whether nothing but white space stands in it.</summary>
    public bool IsBlank => _parts.TrueForAll(part => part.IsBlank);

    /// <summary>Adds <paramref name="words" /> as they are, their special characters escaped.</summary>
    public void AddWords(string words, Emphasis emphasis)
    {
        HashSet<int> references = CharacterReference().Matches(words).Select(reference => reference.Index).ToHashSet();
        int index = 0;
        foreach (Rune character in words.EnumerateRunes())
        {
            _parts.Add(new FormattedPart(references.Contains(index) ? $"\\{character}" : character.ToString().EscapeMarkdown(), emphasis, character, character));
            index += character.Utf16SequenceLength;
        }
    }

    /// <summary>Adds <paramref name="words" /> as code, one stretch with the code right before it.</summary>
    public void AddCode(string words, Emphasis emphasis)
    {
        if (words.Length == 0)
            return;

        if (_parts.Count > 0 && _parts[^1].Code is { } before)
            _parts[^1] = FormattedPart.OfCode(before + words, _parts[^1].Emphasis);
        else
            _parts.Add(FormattedPart.OfCode(words, emphasis));
    }

    /// <summary>Adds the link, or the address that may become one, that <paramref name="markdown" /> is.</summary>
    public void AddLink(string markdown, Emphasis emphasis) => _parts.Add(FormattedPart.OfLink(markdown, emphasis));

    /// <summary>The line as Markdown, without the white space around it, that starts no list, line or heading; empty for a blank one.</summary>
    public string ToMarkdown()
    {
        int start = _parts.FindIndex(part => !part.IsBlank);
        if (start < 0)
            return string.Empty;

        FormattedPart[] parts = _parts[start..(_parts.FindLastIndex(part => !part.IsBlank) + 1)].ToArray();
        foreach (Emphasis kept in KEPT)
        {
            (string markdown, List<(int Start, int End)>? emphasised) = Write(parts, kept);
            if (emphasised is not null && (emphasised.Count == 0 || EmphasisIn(markdown).SetEquals(emphasised)))
                return markdown;
        }

        return Write(parts, Emphasis.None).Markdown;
    }

    /// <summary>Where each emphasis outside a link starts and ends in <paramref name="markdown" />, its marks counted.</summary>
    private static HashSet<(int Start, int End)> EmphasisIn(string markdown) => markdown.ParseMarkdown().Descendants<EmphasisInline>().Where(emphasis => !emphasis.IsInLink())
        .Select(emphasis => (emphasis.Span.Start, emphasis.Span.End)).ToHashSet();

    /// <summary><paramref name="parts" /> as Markdown with only the emphasis <paramref name="kept" />, and where each emphasis in it starts and ends; null for where when the marks of two run together.</summary>
    private static (string Markdown, List<(int Start, int End)>? Emphasised) Write(FormattedPart[] parts, Emphasis kept)
    {
        FormattedPart[] settled = parts.Select(part => part with { Emphasis = part.Emphasis & kept }).ToArray();
        foreach ((Emphasis emphasis, _) in MARKS)
            Settle(settled, emphasis);

        StringBuilder markdown = new();
        List<(int Start, int End)> emphasised = new();
        int closed = 0;
        bool didRunTogether = false;
        Append(settled, 0);
        string line = markdown.ToString();
        string escaped = BlockStart().Replace(line, "${number}\\${mark}");
        int added = escaped.Length - line.Length;
        return (escaped, didRunTogether ? null : emphasised.Select(stretch => (stretch.Start + added, stretch.End + added)).ToList());

        void Append(ReadOnlySpan<FormattedPart> stretch, int depth)
        {
            if (depth == MARKS.Length)
            {
                for (int index = 0; index < stretch.Length; index++)
                {
                    bool isPictureMark = stretch[index].Markdown == "!" && index + 1 < stretch.Length && stretch[index + 1].Markdown[0] == '[';
                    markdown.Append(isPictureMark ? "\\" : null).Append(stretch[index].Markdown);
                }

                return;
            }

            (Emphasis emphasis, string mark) = MARKS[depth];
            while (stretch.Length > 0)
            {
                bool isEmphasised = stretch[0].Emphasis.HasFlag(emphasis);
                int length = 1;
                while (length < stretch.Length && stretch[length].Emphasis.HasFlag(emphasis) == isEmphasised)
                    length++;

                int start = markdown.Length;
                didRunTogether |= isEmphasised && start > 0 && start == closed && markdown[^1] == mark[0];
                markdown.Append(isEmphasised ? mark : null);
                Append(stretch[..length], depth + 1);
                markdown.Append(isEmphasised ? mark : null);
                if (isEmphasised)
                {
                    (int Start, int End) whole = (start, markdown.Length - 1);
                    int same = emphasis == Emphasis.Bold ? emphasised.IndexOf((start + mark.Length, whole.End - mark.Length)) : -1;
                    if (same >= 0 && markdown[emphasised[same].Start] == mark[0])
                    {
                        emphasised[same] = whole;
                        whole = (whole.Start + 1, whole.End - 1);
                    }

                    emphasised.Add(whole);
                    closed = markdown.Length;
                }

                stretch = stretch[length..];
            }
        }
    }

    /// <summary>Takes <paramref name="emphasis" /> off the ends of each stretch of <paramref name="parts" /> with it where Markdown would not read its mark: white space, and punctuation right against a word outside.</summary>
    private static void Settle(FormattedPart[] parts, Emphasis emphasis)
    {
        for (int start = 0; start < parts.Length; start++)
        {
            if (!parts[start].Emphasis.HasFlag(emphasis))
                continue;

            int end = start;
            while (end + 1 < parts.Length && parts[end + 1].Emphasis.HasFlag(emphasis))
                end++;

            int next = end;
            while (start <= end && (parts[start].IsBlank || (parts[start].HasMarkFirst && start > 0 && parts[start - 1] is { IsBlank: false, HasMarkLast: false })))
                TakeOff(start++);

            while (end >= start && (parts[end].IsBlank || (parts[end].HasMarkLast && end + 1 < parts.Length && parts[end + 1] is { IsBlank: false, HasMarkFirst: false })))
                TakeOff(end--);

            start = next;
        }

        void TakeOff(int index) => parts[index] = parts[index] with { Emphasis = parts[index].Emphasis & ~emphasis };
    }

    /// <summary>What reads as one character by its name or number.</summary>
    [GeneratedRegex("&(?=#?[0-9A-Za-z]+;)")]
    private static partial Regex CharacterReference();

    /// <summary>What at the start of a line makes it a list item, a rule or the underline of a heading.</summary>
    [GeneratedRegex(@"^(?:(?<number>\d{1,9})(?<mark>[.)])(?=\s|$)|(?<mark>[-+])(?=[\s-]|$)|(?<mark>=)(?==*$))")]
    private static partial Regex BlockStart();
}
