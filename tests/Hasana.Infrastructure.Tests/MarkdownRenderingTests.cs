using Hasana.Domain.Comments;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;

namespace Hasana.Infrastructure.Tests;

public sealed class MarkdownRenderingTests
{
    [Fact]
    public void CommonMark_renders_as_html()
    {
        Assert.Equal("<p>Use <strong>bold</strong>, <em>italic</em> and <code>code</code></p>\n", Render("Use **bold**, *italic* and `code`"));
        Assert.Equal("<h2>Plan</h2>\n<ul>\n<li>one</li>\n<li>two</li>\n</ul>\n<blockquote>\n<p>quote</p>\n</blockquote>\n", Render("## Plan\n\n- one\n- two\n\n> quote"));
    }

    [Fact]
    public void Tables_strikethrough_and_task_lists_render()
    {
        Assert.Contains("<table>", Render("| a | b |\n|---|---|\n| 1 | 2 |"));
        Assert.Contains("<del>gone</del>", Render("~~gone~~"));
        Assert.Contains("type=\"checkbox\"", Render("- [x] done\n- [ ] open"));
    }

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
    [InlineData("[x](javascript:alert(1))", "<p>x</p>\n")]
    [InlineData("[x](JaVaScRiPt:alert(1))", "<p>x</p>\n")]
    [InlineData("[x](data:text/html;base64,PHNjcmlwdD4=)", "<p>x</p>\n")]
    [InlineData("![pic](data:image/png;base64,AAAA)", "<p>pic</p>\n")]
    [InlineData("![pic](javascript:alert(1))", "<p>pic</p>\n")]
    [InlineData("[x](vbscript:run)", "<p>x</p>\n")]
    [InlineData("[x](/relative)", "<p>x</p>\n")]
    [InlineData("[x](file:///etc/passwd)", "<p>x</p>\n")]
    public void A_link_with_a_scheme_that_is_not_allowed_is_its_text(string markdown, string expected) => Assert.Equal(expected, Render(markdown));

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
    [InlineData("<https://example.com>", "<a href=\"https://example.com\">https://example.com</a>")]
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

        Assert.Equal("<p><span class=\"mention\">Sara Ali</span></p>\n", html);
    }

    [Fact]
    public void A_task_link_shows_the_current_name_and_points_at_its_project()
    {
        string html = Render("[#118 old](hasana:task/118)", (new MentionLink(MentionKind.Task, 118), new LinkedItem("#118 Fix login", "/projects/7")));

        Assert.Equal("<p><a href=\"/projects/7\" class=\"mention\">#118 Fix login</a></p>\n", html);
    }

    [Fact]
    public void A_project_link_shows_the_current_name()
    {
        string html = Render("[old](hasana:project/7)", (new MentionLink(MentionKind.Project, 7), new LinkedItem("Q1 <Launch>", "/projects/7")));

        Assert.Equal("<p><a href=\"/projects/7\" class=\"mention\">Q1 &lt;Launch&gt;</a></p>\n", html);
    }

    [Theory]
    [InlineData("[@Sara](hasana:person/99)", "<p>@Sara</p>\n")]
    [InlineData("[@Sara](hasana:team/1)", "<p>@Sara</p>\n")]
    [InlineData("[@Sara](hasana:person/abc)", "<p>@Sara</p>\n")]
    [InlineData("[@Sara](hasana:person/-1)", "<p>@Sara</p>\n")]
    [InlineData("[@Sara](hasana:person/)", "<p>@Sara</p>\n")]
    [InlineData("[@Sara](hasana:person/1/2)", "<p>@Sara</p>\n")]
    [InlineData("[@Sara](hasana:person/99999999999999999999)", "<p>@Sara</p>\n")]
    [InlineData("[the plan](hasana:project/5)", "<p>the plan</p>\n")]
    public void A_hasana_link_that_does_not_resolve_is_its_bracket_text(string markdown, string expected) => Assert.Equal(expected, Render(markdown));

    [Fact]
    public void An_attachment_image_is_its_bracket_text_for_now()
    {
        Assert.Equal("<p>wireframe.png</p>\n", Render("![wireframe.png](hasana:attachment/9)"));
    }

    [Fact]
    public void A_hasana_link_inside_code_is_code()
    {
        Assert.Equal("<p><code>[a](hasana:person/1)</code></p>\n", Render("`[a](hasana:person/1)`", (new MentionLink(MentionKind.Person, 1), new LinkedItem("Sara", null))));
    }

    private static string Render(string markdown, params (MentionLink Link, LinkedItem Item)[] items) =>
        markdown.ParseMarkdown().ToHtml(items.ToDictionary(item => item.Link, item => item.Item));
}
