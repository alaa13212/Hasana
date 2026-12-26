using System.Net;
using Hasana.Application.Extensions;
using Hasana.Domain.Comments;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Hasana.Infrastructure.Tests;

public sealed class NestedMarkdownTests
{
    /// <summary>Levels just over what Markdig renders.</summary>
    private const int OVER_LIMIT = 130;

    /// <summary>More open brackets than Markdig parses.</summary>
    private const int OVER_PARSER_LIMIT = 10_300;

    /// <summary>Levels that end the process in a walk that calls itself for each.</summary>
    private const int DEEP = 24_000;

    private static readonly MentionLink SARA = new(MentionKind.Person, 1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(NestedTexts), OVER_LIMIT)]
    [MemberData(nameof(BracketedTexts))]
    [MemberData(nameof(NestedTexts), DEEP)]
    public void A_text_nested_too_deep_shows_as_typed(string markdown)
    {
        string html = Render(markdown);

        Assert.StartsWith("<p dir=\"ltr\">", html);
        Assert.Equal(markdown, WebUtility.HtmlDecode(html[(html.IndexOf('>') + 1)..^"</p>\n".Length]).Replace("<bdi dir=\"ltr\">", string.Empty).Replace("</bdi>", string.Empty));
        Assert.Equal(html, markdown.ParseMarkdown(Ct).ToHtml(new Dictionary<MentionLink, LinkedItem>(), Ct));
        Assert.Equal(markdown, markdown.ToStoredMarkdown(Ct));
        Assert.Equal(markdown, markdown.ParseMarkdown(Ct).PlainText().Trim());
        Assert.Equal(markdown.Length, markdown.VisibleLength());
        Assert.Empty(markdown.Mentions(Ct));
    }

    [Theory]
    [InlineData("*")]
    [InlineData("> ")]
    [InlineData("- ")]
    public void A_text_nested_less_deep_keeps_its_formatting(string mark)
    {
        const int levels = 40;
        string marks = string.Concat(Enumerable.Repeat(mark, levels));

        string html = Render(mark == "*" ? $"{marks}a{marks}" : $"{marks}a");

        Assert.DoesNotContain(mark.Trim(), html.Replace(">", string.Empty).Replace("&gt;", ">"));
    }

    [Fact]
    public void A_text_nested_too_deep_keeps_its_lines_and_directions_of_addresses()
    {
        string html = Render($"{Deep()}\r\n\r\n# Two https://example.com\nthree");

        Assert.Equal($"<p dir=\"ltr\">{Deep()}<br />\n<br />\n# Two <bdi dir=\"ltr\">https://example.com</bdi><br />\nthree</p>\n", html);
    }

    [Theory]
    [InlineData("[@Secret](hasana:person/1)")]
    [InlineData("[](hasana:person/1)")]
    [InlineData("[a \\[b\\]](<hasana:person/1> \"Secret\")")]
    [InlineData("\\\\[Secret](HASANA:person/1 'Secret')")]
    public void A_mention_in_a_text_nested_too_deep_shows_its_name_and_is_stored_without_one(string mention)
    {
        string markdown = $"{Deep()} {mention} after";

        string html = Render(markdown, (SARA, new LinkedItem("Sara", null)));

        Assert.Contains("<span class=\"mention\" data-kind=\"person\" dir=\"auto\">Sara</span> after", html);
        Assert.DoesNotContain("Secret", html);
        Assert.Equal([SARA], markdown.Mentions(Ct));
        Assert.EndsWith("[](hasana:person/1) after", markdown.ToStoredMarkdown(Ct));
        Assert.DoesNotContain("Secret", markdown.ToStoredMarkdown(Ct));
    }

    [Theory]
    [InlineData("\\[Sara](hasana:person/1)")]
    [InlineData("[Sara](hasana:other/1)")]
    [InlineData("[Sara](https://example.com)")]
    public void Any_other_link_in_a_text_nested_too_deep_stays_as_typed(string link)
    {
        string markdown = $"{Deep()} {link}";

        Assert.Empty(markdown.ParseMarkdown(Ct).Descendants<LinkInline>());
        Assert.Equal(markdown, markdown.ToStoredMarkdown(Ct));
    }

    [Fact]
    public void The_files_of_a_text_nested_too_deep_are_found_replaced_and_left_out()
    {
        string markdown = $"{Deep()} ![](hasana:attachment/4?size=small) [](hasana:attachment/5)";

        Assert.Equal([4, 5], markdown.ParseMarkdown(Ct).AttachmentIds());
        Assert.Equal($"{Deep()} ![](hasana:attachment/9?size=small) ", markdown.ReplaceAttachments(new Dictionary<long, long?> { [4] = 9, [5] = null }, Ct));
        Assert.Equal($"{Deep()}  ", markdown.WithoutAttachments(Ct));
    }

    [Fact]
    public void Storing_a_text_again_changes_nothing_once_its_nesting_goes_with_the_name_of_a_mention()
    {
        string stored = $"- [ ] One\n- [{Deep()}](hasana:person/1)".ToStoredMarkdown(Ct);

        Assert.Equal("- One\n- [](hasana:person/1)", stored);
        Assert.Equal(stored, stored.ToStoredMarkdown(Ct));
    }

    public static TheoryData<string> NestedTexts(int levels) => new(
        $"{Times("**", levels)}a{Times("**", levels)}",
        $"{Times("**", levels)}see https://example.com now{Times("**", levels)}",
        $"x {Times("~~", levels)}a{Times("~~", levels)}",
        $"{Times("> ", levels)}a",
        $"{Times("- ", levels)}a",
        $"{Times("1. ", levels)}a",
        $"{Times("![", levels)}a{Times("](b)", levels)}",
        $"{Times("[![", levels)}a{Times("](b)](c)", levels)}",
        $"[{Times("**", levels)}a{Times("**", levels)}](https://example.com)",
        $"{Times("> ", levels / 2)}{Times("**", levels / 2 + 5)}a{Times("**", levels / 2 + 5)}");

    public static TheoryData<string> BracketedTexts() => new($"{Times("[", OVER_PARSER_LIMIT)}a", $"{Times("*a ", OVER_PARSER_LIMIT)}b");

    private static string Times(string part, int count) => string.Concat(Enumerable.Repeat(part, count));

    private static string Deep() => $"{Times("**", OVER_LIMIT)}a{Times("**", OVER_LIMIT)}";

    private static string Render(string markdown, params (MentionLink Link, LinkedItem Item)[] items) =>
        markdown.ParseMarkdown().ToHtml(items.ToDictionary(item => item.Link, item => item.Item));
}
