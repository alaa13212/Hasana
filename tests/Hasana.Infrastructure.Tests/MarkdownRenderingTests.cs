using Hasana.Application.Extensions;
using Hasana.Domain.Comments;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Hasana.Infrastructure.Tests;

public sealed class MarkdownRenderingTests
{
    /// <summary>More renderings than run at once in all the tests.</summary>
    private const int RENDERINGS = 200;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void CommonMark_renders_as_html()
    {
        Assert.Equal("<p dir=\"ltr\">Use <strong>bold</strong>, <em>italic</em> and <code dir=\"ltr\">code</code></p>\n", Render("Use **bold**, *italic* and `code`"));
        Assert.Equal("<h2 dir=\"ltr\">Plan</h2>\n<ul dir=\"ltr\">\n<li>one</li>\n<li>two</li>\n</ul>\n<blockquote dir=\"ltr\">\n<p dir=\"ltr\">quote</p>\n</blockquote>\n", Render("## Plan\n\n- one\n- two\n\n> quote"));
    }

    [Fact]
    public void Tables_and_strikethrough_render()
    {
        Assert.Contains("<table dir=\"ltr\">", Render("| a | b |\n|---|---|\n| 1 | 2 |"));
        Assert.Contains("<del>gone</del>", Render("~~gone~~"));
    }

    [Theory]
    [InlineData("- [x] done\n- [ ] open", "- done\n- open")]
    [InlineData("* [X]   one\n\n+ [\t] two\n\n1) [ ] three", "* one\n\n+ two\n\n1) three")]
    [InlineData("- [ ] one\n  - [x] two\n    - [ ] three", "- one\n  - two\n    - three")]
    [InlineData("- [ ] first\n\n  - [ ] second\n\n  more", "- first\n\n  - second\n\n  more")]
    [InlineData("> - [ ]\n>   quoted", "> - quoted")]
    [InlineData("- [ ]\r\n  next line", "- next line")]
    [InlineData("- [ ] [x] twice", "- twice")]
    [InlineData("- [x] **bold** and [ ] later", "- **bold** and [ ] later")]
    [InlineData("- [x] named\n\n[x]: https://example.com", "- named\n\n[x]: https://example.com")]
    [InlineData("- [x] Fix\n  ---", "- Fix\n  ---")]
    [InlineData("- [ ] [Sara]: call\n\n[Sara]: hasana:person/4", "- [](hasana:person/4)\\: call\n\n")]
    [InlineData("- [ ] [site]: check\n\n[site]: https://example.com", "- [site]\\: check\n\n[site]: https://example.com")]
    public void A_checklist_is_stored_as_a_plain_list(string typed, string stored)
    {
        Assert.Equal(stored, typed.ToStoredMarkdown(Ct));
        Assert.Equal(stored, stored.ToStoredMarkdown(Ct));
    }

    [Theory]
    [InlineData("- [ ] # not a heading", "<li># not a heading</li>")]
    [InlineData("- [ ] - not a list", "<li>- not a list</li>")]
    [InlineData("- [ ] 12. not a list", "<li>12. not a list</li>")]
    [InlineData("- [ ] > not a quote", "<li>&gt; not a quote</li>")]
    [InlineData("- [ ] ---", "<li>---</li>")]
    [InlineData("- [ ] ```", "<li>```</li>")]
    [InlineData("- [ ] [a]: https://example.com", "<li>[a]: <bdi dir=\"ltr\">https://example.com</bdi></li>")]
    [InlineData("- [ ] - [x] marks", "<li>- [x] marks</li>")]
    [InlineData("- [ ] *one* `two`", "<li><em>one</em> <code dir=\"ltr\">two</code></li>")]
    [InlineData("- [ ] ```two```", "<li><code dir=\"ltr\">two</code></li>")]
    public void The_words_of_a_checklist_item_stay_words_without_its_box(string typed, string expected) =>
        Assert.Equal($"<ul dir=\"ltr\">\n{expected}\n</ul>\n", Render(typed.ToStoredMarkdown(Ct)));

    [Theory]
    [InlineData("- [ ]", "- ", "<ul><li></li></ul>")]
    [InlineData("- [ ] [x]", "- ", "<ul><li></li></ul>")]
    [InlineData("- one\n- [ ]\n- [x] two", "- one\n- \n- two", "<ul><li>one</li><li></li><li>two</li></ul>")]
    [InlineData("1. one\n2. [ ]", "1. one\n2. ", "<ol><li>one</li><li></li></ol>")]
    [InlineData("Left:\n- [ ]", "Left:\n\n- ", "<p>Left:</p><ul><li></li></ul>")]
    [InlineData("Left:\n\n- [ ]", "Left:\n\n- ", "<p>Left:</p><ul><li></li></ul>")]
    [InlineData("Left:\n1. [ ]", "Left:\n\n1. ", "<p>Left:</p><ol><li></li></ol>")]
    [InlineData("> Left:\n> - [ ]", "> Left:\n> \n> - ", "<blockquote><p>Left:</p><ul><li></li></ul></blockquote>")]
    [InlineData("> Left:\n- [ ]", "> Left:\n\n- ", "<blockquote><p>Left:</p></blockquote><ul><li></li></ul>")]
    [InlineData("- one\n  - [ ]", "- one\n  \n  - ", "<ul><li><p>one</p><ul><li></li></ul></li></ul>")]
    [InlineData("- [ ]\n  - [x] child", "- \n  - child", "<ul><li><ul><li>child</li></ul></li></ul>")]
    [InlineData("- [ ]\n\n  - [x] child", "- \n  - child", "<ul><li><ul><li>child</li></ul></li></ul>")]
    public void A_checklist_item_of_only_a_box_is_an_empty_bullet(string typed, string stored, string expected)
    {
        Assert.Equal(stored, typed.ToStoredMarkdown(Ct));
        Assert.Equal(stored, stored.ToStoredMarkdown(Ct));
        Assert.Equal(expected, Render(stored).Replace("\n", string.Empty).Replace(" dir=\"ltr\"", string.Empty).Replace(" dir=\"auto\"", string.Empty));
    }

    [Theory]
    [InlineData("- [x](https://example.com)")]
    [InlineData("- the list[x] and [ ] here")]
    [InlineData("- [y] no tick")]
    [InlineData("- \\[ ] escaped")]
    [InlineData("[ ] no list")]
    [InlineData("```\n- [ ] code\n```")]
    [InlineData("-     - [ ] code")]
    public void What_is_no_checklist_is_stored_as_written(string typed) => Assert.Equal(typed, typed.ToStoredMarkdown(Ct));

    [Fact]
    public void A_script_tag_is_text()
    {
        string html = Render("<script>alert(1)</script>");

        Assert.DoesNotContain("<script", html);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html);
    }

    [Fact]
    public void Inline_html_is_text()
    {
        string html = Render("a <b onclick=\"x()\">bold</b> and <img src=x onerror=alert(1)>");

        Assert.DoesNotContain("<b ", html);
        Assert.DoesNotContain("<img", html);
        Assert.Contains("&lt;b onclick=", html);
    }

    [Fact]
    public void An_html_block_is_text()
    {
        string html = Render("<div class=\"x\">\n<p>hi</p>\n</div>\n\n<!-- note -->");

        Assert.DoesNotContain("<div", html);
        Assert.DoesNotContain("<!--", html);
        Assert.Contains("&lt;div class=", html);
    }

    [Theory]
    [InlineData("[x](javascript:alert(1))", "<p dir=\"ltr\">x</p>\n")]
    [InlineData("[x](JaVaScRiPt:alert(1))", "<p dir=\"ltr\">x</p>\n")]
    [InlineData("[x](data:text/html;base64,PHNjcmlwdD4=)", "<p dir=\"ltr\">x</p>\n")]
    [InlineData("![pic](data:image/png;base64,AAAA)", "<p dir=\"ltr\">pic</p>\n")]
    [InlineData("![pic](javascript:alert(1))", "<p dir=\"ltr\">pic</p>\n")]
    [InlineData("[x](vbscript:run)", "<p dir=\"ltr\">x</p>\n")]
    [InlineData("[x](/relative)", "<p dir=\"ltr\">x</p>\n")]
    [InlineData("[x](file:///etc/passwd)", "<p dir=\"ltr\">x</p>\n")]
    public void A_link_with_a_scheme_that_is_not_allowed_is_its_text(string markdown, string expected) => Assert.Equal(expected, Render(markdown));

    [Fact]
    public void An_autolink_of_a_Hasana_address_is_its_text_and_no_mention()
    {
        string html = Render("See <hasana:task/5> now");

        Assert.Equal("<p dir=\"ltr\">See hasana:task/5 now</p>\n", html);
    }

    [Fact]
    public void An_autolink_with_javascript_is_text()
    {
        string html = Render("<javascript:alert(1)>");

        Assert.DoesNotContain("<a", html);
        Assert.DoesNotContain("href", html);
        Assert.Contains("javascript:alert(1)", html);
    }

    [Theory]
    [InlineData("[x](https://example.com/a?b=1)", "<a href=\"https://example.com/a?b=1\">x</a>")]
    [InlineData("[x](http://example.com)", "<a href=\"http://example.com\">x</a>")]
    [InlineData("[x](mailto:sara@example.com)", "<a href=\"mailto:sara@example.com\">x</a>")]
    [InlineData("<https://example.com>", "<a href=\"https://example.com\" dir=\"ltr\">https://example.com</a>")]
    public void A_link_with_an_allowed_scheme_stays(string markdown, string expected) => Assert.Contains(expected, Render(markdown));

    [Fact]
    public void An_image_from_another_site_is_a_link_to_it_so_readers_never_fetch_it()
    {
        string html = Render("![pic](https://example.com/p.png)");

        Assert.DoesNotContain("<img", html);
        Assert.Contains("<a href=\"https://example.com/p.png\">pic</a>", html);
    }

    [Fact]
    public void A_person_link_shows_the_current_name_without_a_link()
    {
        string html = Render("[@old name](hasana:person/42)", (new MentionLink(MentionKind.Person, 42), new LinkedItem("Sara Ali", null)));

        Assert.Equal("<p dir=\"ltr\"><span class=\"mention\" data-kind=\"person\" dir=\"auto\">Sara Ali</span></p>\n", html);
    }

    [Fact]
    public void A_task_link_shows_the_current_name_and_points_at_its_project()
    {
        string html = Render("[#118 old](hasana:task/118)", (new MentionLink(MentionKind.Task, 118), new LinkedItem("#118 Fix login", "/projects/7")));

        Assert.Equal("<p dir=\"ltr\"><a href=\"/projects/7\" class=\"mention\" data-kind=\"task\" dir=\"auto\">#118 Fix login</a></p>\n", html);
    }

    [Fact]
    public void A_project_link_shows_the_current_name()
    {
        string html = Render("[old](hasana:project/7)", (new MentionLink(MentionKind.Project, 7), new LinkedItem("Q1 <Launch>", "/projects/7")));

        Assert.Equal("<p dir=\"ltr\"><a href=\"/projects/7\" class=\"mention\" data-kind=\"project\" dir=\"auto\">Q1 &lt;Launch&gt;</a></p>\n", html);
    }

    [Theory]
    [InlineData("[@Sara](hasana:person/99)", "person")]
    [InlineData("[#118 Fix login](hasana:task/118)", "task")]
    [InlineData("[Art](hasana:team/1)", "team")]
    [InlineData("[Q1 Launch](hasana:project/5)", "project")]
    [InlineData("[Plan](hasana:portfolio/2)", "portfolio")]
    public void A_mention_that_does_not_resolve_is_a_private_element_of_its_kind_with_no_words_and_never_its_bracket_text(string markdown, string kind) =>
        Assert.Equal($"<p dir=\"ltr\">{PrivateElement(kind)}</p>\n", Render(markdown));

    [Theory]
    [InlineData("[@Sara](hasana:person/abc)", "person")]
    [InlineData("[@Sara](hasana:person/-1)", "person")]
    [InlineData("[@Sara](hasana:person/)", "person")]
    [InlineData("[@Sara](hasana:person/1/2)", "person")]
    [InlineData("[@Sara](hasana:person/99999999999999999999)", "person")]
    [InlineData("![Sara](hasana:task/5)", "task")]
    public void A_mention_address_with_a_known_kind_but_no_usable_id_is_still_a_private_element(string markdown, string kind) =>
        Assert.Equal($"<p dir=\"ltr\">{PrivateElement(kind)}</p>\n", Render(markdown));

    [Theory]
    [InlineData("[@Sara](hasana:unknown/1)", "@Sara")]
    [InlineData("[Sara](hasana:)", "Sara")]
    [InlineData("[Sara](hasana:1/3)", "Sara")]
    public void A_hasana_address_of_an_unknown_kind_is_not_a_mention_and_shows_its_bracket_text(string markdown, string expected) =>
        Assert.Equal($"<p dir=\"ltr\">{expected}</p>\n", Render(markdown));

    [Fact]
    public void A_visible_mention_is_not_private_and_the_same_text_can_hold_both()
    {
        string html = Render("[a](hasana:person/1) [b](hasana:person/2)", (new MentionLink(MentionKind.Person, 1), new LinkedItem("Sara", null)));

        Assert.Equal($"<p dir=\"ltr\"><span class=\"mention\" data-kind=\"person\" dir=\"auto\">Sara</span> {PrivateElement("person")}</p>\n", html);
    }

    [Fact]
    public void An_attachment_the_reader_has_none_of_is_a_private_attachment()
    {
        Assert.Equal($"<p dir=\"ltr\">{PrivateElement("attachment")} {PrivateElement("attachment")}</p>\n", Render("![wireframe.png](hasana:attachment/9) [brief](hasana:attachment/x)"));
    }

    [Fact]
    public void Only_an_attachment_shows_as_an_image()
    {
        string html = Render("![a](hasana:person/1)", (new MentionLink(MentionKind.Person, 1), new LinkedItem("Sara", null)));

        Assert.Equal($"<p dir=\"ltr\">{PrivateElement("person")}</p>\n", html);
    }

    [Fact]
    public void A_hasana_link_inside_code_is_code()
    {
        Assert.Equal("<p dir=\"ltr\"><code dir=\"ltr\">[a](hasana:person/1)</code></p>\n", Render("`[a](hasana:person/1)`", (new MentionLink(MentionKind.Person, 1), new LinkedItem("Sara", null))));
    }

    [Fact]
    public void A_rendering_cancelled_in_a_list_leaves_later_texts_their_paragraphs()
    {
        for (int i = 0; i < RENDERINGS; i++)
            CancelInList();

        Assert.All(Enumerable.Range(0, RENDERINGS), _ => Assert.Equal("<p dir=\"ltr\">x</p>\n", Render("x")));
    }

    /// <summary>Renders a list that cancels its own rendering when the link in it is written.</summary>
    private static void CancelInList()
    {
        using CancellationTokenSource request = new();
        MarkdownDocument document = "- [a](https://example.com)".ParseMarkdown(Ct);
        CancelWithLink(document, request);

        Assert.Throws<OperationCanceledException>(() => document.ToHtml(new Dictionary<MentionLink, LinkedItem>(), request.Token));
    }

    /// <summary>Has writing the link in <paramref name="document" /> cancel <paramref name="request" />.</summary>
    private static void CancelWithLink(MarkdownDocument document, CancellationTokenSource request) =>
        document.Descendants<LinkInline>().Single().GetDynamicUrl = () =>
        {
            request.Cancel();
            return "https://example.com";
        };

    private static string PrivateElement(string kind) => $"<span class=\"mention mention-private\" data-kind=\"{kind}\"></span>";

    private static string Render(string markdown, params (MentionLink Link, LinkedItem Item)[] items) =>
        markdown.ParseMarkdown().ToHtml(items.ToDictionary(item => item.Link, item => item.Item));
}
