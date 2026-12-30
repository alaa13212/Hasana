using Hasana.Domain.Extensions;

namespace Hasana.Domain.Tests;

public sealed class NumberExtensionsTests
{
    [Theory]
    [InlineData("٣", 3)]
    [InlineData("۴۵", 45)]
    [InlineData(" 12 ", 12)]
    [InlineData("-٧", -7)]
    [InlineData("1,000", 1000)]
    [InlineData("2.5", null)]
    [InlineData("many", null)]
    [InlineData("", null)]
    public void A_typed_whole_number_is_read_in_Arabic_and_in_Western_digits(string typed, int? number) => Assert.Equal(number, typed.ReadTyped<int>());

    [Theory]
    [InlineData("١٢٫٥", "12.5")]
    [InlineData("١٢.٥", "12.5")]
    [InlineData("1250.5", "1250.5")]
    [InlineData("12-", null)]
    [InlineData("1,000", "1000")]
    [InlineData("1,234.50", "1234.50")]
    [InlineData(" -12,345,678 ", "-12345678")]
    [InlineData("١٬٢٣٤٫٥", "1234.5")]
    [InlineData("١,٠٠٠", "1000")]
    [InlineData("1,5", null)]
    [InlineData("1,00", null)]
    [InlineData("1,0000", null)]
    [InlineData("1000,000", null)]
    [InlineData("1,,000", null)]
    [InlineData(",000", null)]
    [InlineData("1,000,", null)]
    [InlineData("0,500", null)]
    [InlineData("1.234,500", null)]
    [InlineData("1،000", null)]
    [InlineData("1e30", null)]
    public void A_typed_number_is_read_with_Arabic_or_Western_marks_for_decimals_and_groups_of_three(string typed, string? number) =>
        Assert.Equal(number, typed.ReadTyped<decimal>()?.ToInvariantString());
}
