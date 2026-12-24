using Markdig;
using Markdig.Helpers;
using Markdig.Syntax;

namespace Hasana.Application.RichText;

/// <summary>The work one parse may take, counted from the text alone, never by a clock, in units of about a nanosecond.</summary>
public sealed class ParseWork
{
    /// <summary>The most work spent on a text of a person.</summary>
    private const long MAX_UNITS = 500_000_000;

    /// <summary>The work an ordinary text stays far below.</summary>
    private const long MAX_QUICK_UNITS = 10_000_000;

    /// <summary>What a line or a mark that may open something takes, its place in memory included.</summary>
    private const long STEP_UNITS = 2_500;

    /// <summary>What a mark takes for each bracket and emphasis mark before it in its paragraph.</summary>
    private const long EARLIER_MARK_UNITS = 6;

    /// <summary>What a line that starts with a bracket takes for each such line before it in its paragraph.</summary>
    private const long EARLIER_DEFINITION_UNITS = 4;

    /// <summary>What a line takes for each list and list item it stands in.</summary>
    private const long LIST_UNITS = 150;

    /// <summary>What a character read in search of the end of a link takes.</summary>
    private const long LINK_CHARACTER_UNITS = 3;

    private readonly CancellationToken _cancellationToken;
    private long _left;
    private Block? _definitionParagraph;
    private int _definitions;
    private LeafBlock? _markParagraph;
    private int _marks;

    /// <summary>Whether the text needed more work than it may take.</summary>
    public bool IsOver => _left < 0;

    private ParseWork(long units, CancellationToken cancellationToken)
    {
        _left = units;
        _cancellationToken = cancellationToken;
    }

    /// <summary>The work a text of a person may take.</summary>
    public static ParseWork Limited(CancellationToken cancellationToken) => new(MAX_UNITS, cancellationToken);

    /// <summary>The work a first look at a text may take, enough for an ordinary one.</summary>
    public static ParseWork Quick(CancellationToken cancellationToken) => new(MAX_QUICK_UNITS, cancellationToken);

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

    /// <summary>Counts the mark <paramref name="rest" /> starts with, within <paramref name="paragraph" />.</summary>
    internal void SpendOnMark(LeafBlock? paragraph, StringSlice rest)
    {
        if (paragraph != _markParagraph)
            (_markParagraph, _marks) = (paragraph, 0);

        Spend(STEP_UNITS);
        switch (rest.CurrentChar)
        {
            case '[' or '*' or '_' or '~':
                Spend(EARLIER_MARK_UNITS * _marks++);
                break;
            case ']':
                Spend(EARLIER_MARK_UNITS * _marks);
                if (rest.PeekChar() == '(')
                    Spend(LINK_CHARACTER_UNITS * LinkLength(rest));

                break;
        }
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
