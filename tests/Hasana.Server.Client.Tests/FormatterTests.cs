using Hasana.Server.Client.Formatting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class FormatterTests : LocalisedContextBase
{
    private static readonly DateTimeOffset NOW = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(NOW);

    public FormatterTests() => Services.AddSingleton<TimeProvider>(_clock);

    [Theory]
    [InlineData("en", 3, "3 hours ago")]
    [InlineData("ar", 3, "منذ 3 ساعات")]
    public void A_relative_time_reads_against_the_clock_in_the_interface_language(string code, int hoursAgo, string expected)
    {
        UseLanguage(code);

        Assert.Equal(expected, Services.GetRequiredService<IFormatter>().RelativeTime(NOW.AddHours(-hoursAgo)));
    }

    [Fact]
    public void A_relative_time_follows_the_clock_as_it_moves()
    {
        UseLanguage("en");
        IFormatter formatter = Services.GetRequiredService<IFormatter>();
        DateTimeOffset commentedAt = NOW;

        Assert.Equal("now", formatter.RelativeTime(commentedAt));
        _clock.Advance(TimeSpan.FromDays(2));
        Assert.Equal("2 days ago", formatter.RelativeTime(commentedAt));
    }

    [Fact]
    public void A_time_in_the_future_reads_as_from_now()
    {
        UseLanguage("en");

        Assert.Equal("2 minutes from now", Services.GetRequiredService<IFormatter>().RelativeTime(NOW.AddMinutes(2)));
    }

    [Fact]
    public void An_absolute_time_reads_in_the_browser_time_zone_and_the_interface_language()
    {
        _clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("riyadh", TimeSpan.FromHours(3), "Riyadh", "Riyadh"));
        UseLanguage("en");

        Assert.Equal("8 Dec 3:00 PM", PlainSpaces(Services.GetRequiredService<IFormatter>().BrowserTime(NOW)));
    }

    [Theory]
    [InlineData("en", 0, "8 Dec")]
    [InlineData("en", 30, "7 Jan")]
    [InlineData("en", 200, "26 Jun 2027")]
    [InlineData("ar", 0, "8 ديسمبر")]
    [InlineData("ar", 30, "7 يناير")]
    public void A_moments_date_has_its_year_only_when_it_is_over_half_a_year_away(string code, int days, string date)
    {
        UseLanguage(code);

        Assert.Equal(date, Services.GetRequiredService<IFormatter>().BrowserDate(NOW.AddDays(days)));
    }
}
