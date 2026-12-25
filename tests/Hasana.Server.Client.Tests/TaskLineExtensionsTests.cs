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
    [InlineData("\uF0D8\tShade")]
    [InlineData("\uF0FC\tShade")]
    [InlineData("\uF076\tShade")]
    [InlineData("➢ Shade")]
    [InlineData("►\tShade")]
    [InlineData("◆ Shade")]
    [InlineData("- 1. Shade")]
    [InlineData("☐ 1. Shade")]
    [InlineData("- [ ] 1. Shade")]
    [InlineData("- - Shade")]
    [InlineData("1)Shade")]
    public void The_bullet_number_and_tick_box_a_line_starts_with_go(string line) => Assert.Equal(["Shade"], line.ToTaskNames());

    [Theory]
    [InlineData("1.\u200F تلوين")]
    [InlineData("•\u200F تلوين")]
    [InlineData("1-تلوين")]
    [InlineData("1ـ تلوين")]
    [InlineData("1.تلوين")]
    public void So_do_those_of_a_line_in_Arabic(string line) => Assert.Equal(["تلوين"], line.ToTaskNames());

    [Theory]
    [InlineData("3-day trip")]
    [InlineData("2026. Plan")]
    [InlineData("3.5 metres")]
    [InlineData("-5 degrees in the hall")]
    [InlineData("1.5 litres of ink")]
    [InlineData("2026 plan")]
    [InlineData("3 posters - large")]
    [InlineData("o clock")]
    [InlineData("[draft] Shade")]
    [InlineData("تلوين الغلاف")]
    public void Words_that_only_look_like_one_stay(string line) => Assert.Equal([line], line.ToTaskNames());

    [Theory]
    [InlineData("- 3-day trip", "3-day trip")]
    [InlineData("1. 3.5 metres", "3.5 metres")]
    [InlineData("1) -5 degrees", "-5 degrees")]
    public void Nor_do_they_go_after_a_marker(string line, string name) => Assert.Equal([name], line.ToTaskNames());

    [Fact]
    public void Empty_lines_are_left_out_and_indented_ones_are_lines_like_the_rest() =>
        Assert.Equal(["Outline", "Hands", "Shade", "Letter"], "Outline\r\n\r\n    - Hands\n  \n-\n- [ ]\n\tShade\rLetter\n".ToTaskNames());
}
