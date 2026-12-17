using Hasana.Domain.Organisations;

namespace Hasana.Domain.Tests;

public sealed class BrandColourTests
{
    [Fact]
    public void Contrast_is_measured_as_WCAG_does()
    {
        BrandColour black = BrandColour.Parse("#000000")!.Value;

        Assert.Equal(21, black.ContrastWith(BrandColour.BackgroundOf(ColourMode.Light)), 2);
    }

    [Theory]
    [InlineData("#ffd400", ColourMode.Light)]
    [InlineData("#0b1f4d", ColourMode.Dark)]
    [InlineData("#767676", ColourMode.Dark)]
    public void The_offered_shade_is_the_nearest_that_reads(string hex, ColourMode mode)
    {
        BrandColour colour = BrandColour.Parse(hex)!.Value;

        BrandColour shade = colour.ReadableShadeIn(mode);

        Assert.False(colour.IsReadableIn(mode));
        Assert.True(shade.IsReadableIn(mode));
        Assert.True(shade.ContrastWith(BrandColour.BackgroundOf(mode)) < 4.7);
    }

    [Theory]
    [InlineData("#0b5cad", "#ffffff")]
    [InlineData("#8ab4f8", "#171a1c")]
    public void Button_text_is_light_on_a_dark_colour_and_dark_on_a_light_one(string hex, string text) =>
        Assert.Equal(text, BrandColour.Parse(hex)!.Value.TextColour().Hex);

    [Theory]
    [InlineData(null)]
    [InlineData("blue")]
    [InlineData("#12345")]
    [InlineData("#gggggg")]
    public void Only_six_digits_after_a_hash_are_a_colour(string? text) => Assert.Null(BrandColour.Parse(text));

    [Fact]
    public void The_brand_colour_leaves_links_inside_alerts_and_lists_as_they_are() =>
        Assert.Contains("a.link:not(.list-row *,.task-table *,.board-card *,.alert *)", BrandStyle.Css("#0b5cad", "#8ab4f8"), StringComparison.Ordinal);
}
