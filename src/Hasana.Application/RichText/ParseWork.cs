using Markdig;
using Markdig.Helpers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Hasana.Application.RichText;

/// <summary>The work one parse may take, counted from the text alone, in units of a nanosecond or two.</summary>
public sealed class ParseWork
{
    /// <summary>The most work spent on a text of a person.</summary>
    private const long MAX_UNITS = 500_000_000;

    /// <summary>The most work spent on all that someone without an account sends at once.</summary>
    private const long MAX_OUTSIDE_UNITS = 250_000_000;

    /// <summary>What a line or a mark that may open something takes, its place in memory included.</summary>
    private const long STEP_UNITS = 2_500;

    /// <summary>What a part of a line takes for each bracket and emphasis mark still open before it in its paragraph.</summary>
    private const long OPEN_MARK_UNITS = 3;

    /// <summary>What the end of a bracket takes for each part directly in it.</summary>
    private const long BRACKETED_PART_UNITS = 12;

    /// <summary>What a line that starts with a bracket takes for each such line before it in its paragraph.</summary>
    private const long EARLIER_DEFINITION_UNITS = 4;

    /// <summary>What a line takes for each list and list item it stands in.</summary>
    private const long LIST_UNITS = 150;

    /// <summary>What a character read in search of the end of a link takes.</summary>
    private const long LINK_CHARACTER_UNITS = 3;

    /// <summary>The work a text may take in each round of reading; an ordinary one stays far below the first.</summary>
    private static readonly long[] ROUND_UNITS = [10_000_000, 50_000_000, 250_000_000, MAX_UNITS];

    /// <summary>How many rounds reading takes until a text has had all the work it may take.</summary>
    public static int RoundCount => ROUND_UNITS.Length;

    private readonly CancellationToken _cancellationToken;
    private long _left;
    private Block? _definitionParagraph;
    private int _definitions;
    private Inline? _lastPart;
    private Inline? _openMark;
    private int _openMarks;

    /// <summary>Whether the text needed more work than it may take.</summary>
    public bool IsOver => _left < 0;

    private ParseWork(long units, CancellationToken cancellationToken)
    {
        _left = units;
        _cancellationToken = cancellationToken;
    }

    /// <summary>The work a text of a person may take.</summary>
    public static ParseWork Limited(CancellationToken cancellationToken) => new(MAX_UNITS, cancellationToken);

    /// <summary>The work that all the texts someone without an account sends at once may take together.</summary>
    public static ParseWork FromOutside(CancellationToken cancellationToken) => new(MAX_OUTSIDE_UNITS, cancellationToken);

    /// <summary>The work a text may take in the round of reading with the number <paramref name="round" />, from 0 on.</summary>
    public static ParseWork InRound(int round, CancellationToken cancellationToken) => new(ROUND_UNITS[round], cancellationToken);

    /// <summary>Work that ends only with <paramref name="cancellationToken" />.</summary>
    public static ParseWork Unlimited(CancellationToken cancellationToken) => new(long.MaxValue, cancellationToken);

    /// <summary>The context of the parse this work is spent on.</summary>
    internal MarkdownParserContext CreateContext()
    {
        MarkdownParserContext context = new();
        context.Properties[typeof(ParseWork)] = this;
        return context;
    }

    /// <summary>The work of the parse with <paramref name="context" />; null for a parse nobody limits.</summary>
    internal static ParseWork? In(MarkdownParserContext? context) => context?.Properties.TryGetValue(typeof(ParseWork), out object? kept) == true ? kept as ParseWork : null;

    /// <summary>Throws once the request has ended.</summary>
    internal void Check() => _cancellationToken.ThrowIfCancellationRequested();

    /// <summary>Counts a line, or a part of one, that starts with <paramref name="first" /> under the text of <paramref name="paragraph" />.</summary>
    internal void SpendOnLine(Block? paragraph, char first)
    {
        if (paragraph is null || paragraph != _definitionParagraph)
            (_definitionParagraph, _definitions) = (paragraph, 0);

        if (first == '[')
            Spend(EARLIER_DEFINITION_UNITS * _definitions++);

        Spend(STEP_UNITS);
    }

    /// <summary>Counts one list or list item that a line stands in.</summary>
    internal void SpendOnList() => Spend(LIST_UNITS);

    /// <summary>Counts the mark <paramref name="rest" /> starts with, and <paramref name="before" />, the part of its paragraph read last, unless that is counted.</summary>
    internal void SpendOnMark(Inline? before, StringSlice rest)
    {
        Spend(STEP_UNITS);
        if (before != _lastPart)
        {
            _lastPart = before;
            CountOpenMarks(before?.Parent);
            Spend(OPEN_MARK_UNITS * _openMarks * (before is LiteralInline ? 2 : 1));
        }

        if (rest.CurrentChar != ']')
            return;

        int passed = 0;
        Inline? bracket = before;
        for (; bracket is not (null or LinkDelimiterInline); bracket = bracket.Parent)
            passed++;

        Spend(OPEN_MARK_UNITS * passed);
        if (bracket is not LinkDelimiterInline opening)
            return;

        _openMark = null;
        Spend(BRACKETED_PART_UNITS * opening.Count());
        if (rest.PeekChar() == '(')
            Spend(LINK_CHARACTER_UNITS * LinkLength(rest));
    }

    /// <summary>Finds how many marks are open at <paramref name="innermost" />, going on from those counted before.</summary>
    private void CountOpenMarks(Inline? innermost)
    {
        int added = 0;
        Inline? open = innermost;
        for (; open is not null && open != _openMark; open = open.Parent)
            added++;

        _openMarks = open is null ? added : _openMarks + added;
        _openMark = innermost;
    }

    /// <summary>How many characters are read to find the end of the link whose address starts after the bracket <paramref name="rest" /> starts with.</summary>
    private static int LinkLength(StringSlice rest)
    {
        int depth = 0;
        int position = rest.Start + 1;
        for (; position <= rest.End; position++)
        {
            char character = rest.Text[position];
            if (character == '\\')
                position++;
            else if (character == '(')
                depth++;
            else if (character == ')' && --depth == 0)
                break;
        }

        return position - rest.Start;
    }

    private void Spend(long units)
    {
        Check();
        _left -= units;
        if (IsOver)
            throw new TextTooTangledException();
    }
}
