using Hasana.Application.Branding;

namespace Hasana.Application.Tests;

public sealed class BrandStyleTests
{
    [Fact]
    public void The_brand_colour_leaves_links_inside_alerts_and_lists_as_they_are() =>
        Assert.Contains("a.link:not(.list-row *,.task-table *,.board-card *,.alert *)", BrandStyle.Css("#0b5cad", "#8ab4f8"), StringComparison.Ordinal);

    [Fact]
    public void The_dark_colour_shows_on_a_page_shown_dark_whatever_the_device_is_set_to()
    {
        string css = BrandStyle.Css("#0b5cad", "#8ab4f8");

        Assert.StartsWith(":root{--color-primary:#0b5cad", css, StringComparison.Ordinal);
        Assert.Contains(":root[data-theme=hasana-dark]{--color-primary:#8ab4f8", css, StringComparison.Ordinal);
        Assert.DoesNotContain("@media", css, StringComparison.Ordinal);
    }
}
