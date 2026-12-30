using Hasana.Domain.Tasks;

namespace Hasana.Domain.Tests;

public sealed class DurationTests
{
    [Theory]
    [InlineData("1.5h", 5400)]
    [InlineData("90m", 5400)]
    [InlineData("1h 30m", 5400)]
    [InlineData("1h30m", 5400)]
    [InlineData(" 1 Hour 30 Minutes ", 5400)]
    [InlineData("2hrs", 7200)]
    [InlineData("24h 30m", 88200)]
    [InlineData("0m", 0)]
    [InlineData("1 س 30 د", 5400)]
    [InlineData("١٫٥ ساعة", 5400)]
    [InlineData("3 ساعات ١٥ دقيقة", 11700)]
    [InlineData("0.33h", 1200)]
    [InlineData("100000h", 360000000)]
    public void What_a_person_types_is_read_in_hours_and_minutes_to_the_nearest_minute(string typed, int seconds) => Assert.Equal(seconds, Duration.Read(typed));

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("90")]
    [InlineData("2d")]
    [InlineData("-1h")]
    [InlineData("30m 1h")]
    [InlineData("1h 1h")]
    [InlineData("soon")]
    [InlineData("100001h")]
    [InlineData("99999999999999999999999999999999999999h")]
    public void Days_numbers_without_a_unit_and_what_is_too_long_are_not_read(string? typed) => Assert.Null(Duration.Read(typed));

    [Theory]
    [InlineData(88200, "24h 30m")]
    [InlineData(5400, "1h 30m")]
    [InlineData(172800, "48h")]
    [InlineData(2700, "45m")]
    [InlineData(0, "0m")]
    [InlineData(4320000, "1200h")]
    public void A_value_is_written_in_hours_and_minutes_and_never_in_days(int seconds, string written) => Assert.Equal(written, Duration.Write(seconds));

    [Theory]
    [InlineData(5400, true)]
    [InlineData(0, true)]
    [InlineData(5430, false)]
    [InlineData(-60, false)]
    [InlineData(Duration.MAX_SECONDS + 60, false)]
    public void Only_whole_minutes_up_to_the_longest_value_can_be_kept(int seconds, bool isValid) => Assert.Equal(isValid, Duration.IsValid(seconds));

    [Theory]
    [InlineData(1440, 86400)]
    [InlineData(12.5, 780)]
    [InlineData(0.2, 60)]
    [InlineData(0, 0)]
    [InlineData(6_000_000, Duration.MAX_SECONDS)]
    [InlineData(6_000_001, null)]
    [InlineData(-0.2, null)]
    public void Minutes_become_whole_ones_at_least_one_above_none(double minutes, int? seconds) => Assert.Equal(seconds, Duration.OfMinutes((decimal)minutes));
}
