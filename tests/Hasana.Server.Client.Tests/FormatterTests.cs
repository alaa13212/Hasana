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

    [Theory]
    [InlineData(1, "yesterday", "أمس")]
    [InlineData(2, "2 days ago", "منذ يومين")]
    [InlineData(10, "10 days ago", "منذ 10 أيام")]
    [InlineData(20, "20 days ago", "منذ 20 يومًا")]
    [InlineData(28, "one month ago", "منذ شهر")]
    [InlineData(60, "2 months ago", "منذ شهرين")]
    [InlineData(100, "3 months ago", "منذ 3 أشهر")]
    [InlineData(335, "11 months ago", "منذ 11 شهرًا")]
    [InlineData(360, "one year ago", "منذ سنة")]
    [InlineData(800, "2 years ago", "منذ سنتين")]
    [InlineData(-1, "tomorrow", "غدًا")]
    [InlineData(-12, "12 days from now", "بعد 12 يومًا")]
    public void Days_and_longer_take_the_noun_their_number_asks_for(int daysAgo, string english, string arabic) => Assert.Equal((english, arabic), WordsFor(TimeSpan.FromDays(daysAgo)));

    [Theory]
    [InlineData(1, "one second ago", "منذ ثانية")]
    [InlineData(5, "5 seconds ago", "منذ 5 ثوانٍ")]
    [InlineData(60, "a minute ago", "منذ دقيقة")]
    [InlineData(120, "2 minutes ago", "منذ دقيقتين")]
    [InlineData(660, "11 minutes ago", "منذ 11 دقيقة")]
    [InlineData(3600, "an hour ago", "منذ ساعة")]
    [InlineData(7200, "2 hours ago", "منذ ساعتين")]
    [InlineData(-18000, "5 hours from now", "بعد 5 ساعات")]
    public void Hours_and_shorter_take_the_noun_their_number_asks_for(int secondsAgo, string english, string arabic) => Assert.Equal((english, arabic), WordsFor(TimeSpan.FromSeconds(secondsAgo)));

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void The_size_of_an_empty_file_is_in_bytes(string code)
    {
        UseLanguage(code);

        IFormatter formatter = Services.GetRequiredService<IFormatter>();

        Assert.Equal(["0 B", "1 B", "2 KB"], new long[] { 0, 1, 2048 }.Select(formatter.FileSize));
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

    /// <summary>A moment that lies <paramref name="ago" /> back, in English and in Arabic.</summary>
    private (string English, string Arabic) WordsFor(TimeSpan ago)
    {
        IFormatter formatter = Services.GetRequiredService<IFormatter>();
        UseLanguage("en");
        string english = formatter.RelativeTime(NOW - ago);
        UseLanguage("ar");
        return (english, formatter.RelativeTime(NOW - ago));
    }
}
