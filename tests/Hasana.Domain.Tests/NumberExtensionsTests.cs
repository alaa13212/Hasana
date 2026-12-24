using Hasana.Domain.Extensions;

namespace Hasana.Domain.Tests;

public sealed class NumberExtensionsTests
{
    [Theory]
    [InlineData("٣", 3)]
    [InlineData("۴۵", 45)]
    [InlineData(" 12 ", 12)]
    [InlineData("-٧", -7)]
    [InlineData("2.5", null)]
    [InlineData("many", null)]
    [InlineData("", null)]
    public void A_typed_whole_number_is_read_in_Arabic_and_in_Western_digits(string typed, int? number) => Assert.Equal(number, typed.ReadTyped<int>());

    [Theory]
    [InlineData("١٢٫٥", "12.5")]
    [InlineData("١٢.٥", "12.5")]
    [InlineData("1250.5", "1250.5")]
    [InlineData("12-", null)]
    [InlineData("1,250", null)]
    [InlineData("1e30", null)]
    public void A_typed_number_is_read_with_an_Arabic_or_a_Western_decimal_mark(string typed, string? number) =>
        Assert.Equal(number, typed.ReadTyped<decimal>()?.ToInvariantString());
}
