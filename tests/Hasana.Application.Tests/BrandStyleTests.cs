using Hasana.Application.Branding;

namespace Hasana.Application.Tests;

public sealed class BrandStyleTests
{
    [Fact]
    public void The_brand_colour_leaves_links_inside_alerts_and_lists_as_they_are() =>
        Assert.Contains("a.link:not(.list-row *,.task-table *,.board-card *,.alert *)", BrandStyle.Css("#0b5cad", "#8ab4f8"), StringComparison.Ordinal);
}
