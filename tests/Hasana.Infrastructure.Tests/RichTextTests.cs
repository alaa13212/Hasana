using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Tests;

public sealed class RichTextTests
{
    [Theory]
    [InlineData("<b>bold</b>")]
    [InlineData("<i>italic</i>")]
    [InlineData("<div>first</div><div>second</div>")]
    [InlineData("<u>under</u><ul><li>one</li></ul><h2>head</h2><blockquote>quote</blockquote>")]
    [InlineData("<a href=\"https://example.com\">link</a>")]
    public void The_html_a_browser_editor_writes_survives(string html) => Assert.Equal(html, html.Sanitise());

    [Fact]
    public void Scripts_handlers_and_unknown_links_are_dropped()
    {
        Assert.Equal("<b>x</b>", "<b onclick=\"a()\">x</b><script>a()</script>".Sanitise());
        Assert.DoesNotContain("javascript", "<a href=\"javascript:a()\">x</a>".Sanitise());
    }

    [Fact]
    public void A_list_a_browser_wraps_in_a_paragraph_is_stored_as_valid_nesting_beside_two_empty_paragraphs()
    {
        Assert.Equal("<p></p><ol><li>one</li></ol><p></p>", "<p><ol><li>one</li></ol></p>".Sanitise());
    }
}
