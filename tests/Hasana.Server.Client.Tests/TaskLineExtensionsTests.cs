using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class TaskLineExtensionsTests
{
    [Theory]
    [InlineData("- Shade")]
    [InlineData("* Shade")]
    [InlineData("+ Shade")]
    [InlineData("– Shade")]
    [InlineData("•\tShade")]
    [InlineData("•Shade")]
    [InlineData("o\tShade")]
    [InlineData("\uF0B7 Shade")]
    [InlineData("\u200F• Shade")]
    [InlineData("1. Shade")]
    [InlineData("12) Shade")]
    [InlineData("(3) Shade")]
    [InlineData("2.1. Shade")]
    [InlineData("٣- Shade")]
    [InlineData("[ ] Shade")]
    [InlineData("- [x] Shade")]
    [InlineData("1. [X] Shade")]
    [InlineData("☐ Shade")]
    [InlineData("☑\uFE0F Shade")]
    [InlineData("    - Shade  ")]
    public void The_bullet_number_and_tick_box_a_line_starts_with_go(string line) => Assert.Equal(["Shade"], line.ToTaskNames());

    [Theory]
    [InlineData("-5 degrees in the hall")]
    [InlineData("1.5 litres of ink")]
    [InlineData("2026 plan")]
    [InlineData("3 posters - large")]
    [InlineData("o clock")]
    [InlineData("[draft] Shade")]
    [InlineData("تلوين الغلاف")]
    public void Words_that_only_look_like_one_stay(string line) => Assert.Equal([line], line.ToTaskNames());

    [Fact]
    public void Empty_lines_are_left_out_and_indented_ones_are_lines_like_the_rest() =>
        Assert.Equal(["Outline", "Hands", "Shade", "Letter"], "Outline\r\n\r\n    - Hands\n  \n-\n- [ ]\n\tShade\rLetter\n".ToTaskNames());
}
