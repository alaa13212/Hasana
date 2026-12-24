using System.Text.RegularExpressions;
using Hasana.Domain.Comments;
using Markdig.Helpers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Hasana.Application.RichText;

/// <summary>A document that is one paragraph of its Markdown as typed, line by line, in which only the Hasana links written inline are links.</summary>
internal static partial class PlainDocument
{
    private const string LINK = "link";
    private const string IMAGE = "image";
    private const string TEXT = "text";
    private const string ADDRESS = "address";

    /// <summary>The document of <paramref name="markdown" />.</summary>
    public static MarkdownDocument Of(string markdown, ParseWork work)
    {
        ContainerInline line = new();
        int position = 0;
        foreach (Match match in EscapesAndHasanaLinks().Matches(markdown))
        {
            work.Check();
            string address = match.Groups[ADDRESS].Value;
            if (!match.Groups[LINK].Success || !MentionLink.TryParseKind(address, out _))
                continue;

            AppendLines(line, new StringSlice(markdown, position, match.Index - 1));
            LinkInline link = new(address, string.Empty) { IsImage = match.Groups[IMAGE].Length > 0, Span = new SourceSpan(match.Index, match.Index + match.Length - 1) };
            line.AppendChild(link.AppendChild(new LiteralInline(match.Groups[TEXT].Value)));
            position = match.Index + match.Length;
        }

        AppendLines(line, new StringSlice(markdown, position, markdown.Length - 1));
        MarkdownDocument document = [new ParagraphBlock { Inline = line, Span = new SourceSpan(0, markdown.Length - 1) }];
        document.SetData(typeof(PlainDocument), true);
        return document;
    }

    /// <summary>How many characters <paramref name="markdown" /> has besides the names in its Mentions, each on one line.</summary>
    public static int LengthWithoutNames(string markdown)
    {
        int length = markdown.Length;
        foreach (Match match in EscapesAndHasanaLinks().Matches(markdown))
        {
            Group name = match.Groups[TEXT];
            if (name.Success && MentionLink.TryParseKind(match.Groups[ADDRESS].Value, out _) && !name.ValueSpan.ContainsAny('\r', '\n'))
                length -= name.Length;
        }

        return length;
    }

    /// <summary>Whether <paramref name="document" /> was made by <see cref="Of" />.</summary>
    public static bool Is(MarkdownDocument document) => document.ContainsData(typeof(PlainDocument));

    /// <summary>Adds <paramref name="text" /> to <paramref name="line" />, with a hard break for each end of a line.</summary>
    private static void AppendLines(ContainerInline line, StringSlice text)
    {
        ReadOnlySpan<char> all = text.AsSpan();
        int start = 0;
        for (int length; (length = all[start..].IndexOfAny('\r', '\n')) >= 0;)
        {
            AppendText(line, new StringSlice(text.Text, text.Start + start, text.Start + start + length - 1));
            line.AppendChild(new LineBreakInline { IsHard = true });
            start += length + (all[(start + length)..].StartsWith("\r\n") ? 2 : 1);
        }

        AppendText(line, new StringSlice(text.Text, text.Start + start, text.End));
    }

    private static void AppendText(ContainerInline line, StringSlice text)
    {
        if (!text.IsEmpty)
            line.AppendChild(new LiteralInline(text));
    }

    /// <summary>An escaped character, or an inline link or image of a <c>hasana:</c> address, with or without a title.</summary>
    [GeneratedRegex("""\\.|(?<link>(?<image>!?)\[(?<text>(?:\\.|[^\[\]\\])*)\]\(\s*<?(?<address>hasana:[^\s<>()]*)>?(?:\s+(?:"[^"]*"|'[^']*'|\([^()]*\)))?\s*\))""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline | RegexOptions.ExplicitCapture)]
    private static partial Regex EscapesAndHasanaLinks();
}
