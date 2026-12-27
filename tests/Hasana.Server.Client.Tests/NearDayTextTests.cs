using Hasana.Domain.Calendar;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class NearDayTextTests : LocalisedContextBase
{
    private static readonly DateOnly TODAY = new(2026, 12, 8);

    private readonly WorkingCalendar _calendar = new(new CalendarSettings([DayOfWeek.Sunday], "UTC"), new FakeTimeProvider(new DateTimeOffset(TODAY, new TimeOnly(9, 0), TimeSpan.Zero)));

    [Theory]
    [InlineData("en", 0, "Today")]
    [InlineData("en", 1, "Tomorrow")]
    [InlineData("en", -1, "Yesterday")]
    [InlineData("en", 3, "in 3 days")]
    [InlineData("en", -7, "7 days ago")]
    [InlineData("en", 8, null)]
    [InlineData("en", -8, null)]
    [InlineData("ar", 0, "اليوم")]
    [InlineData("ar", 2, "بعد يومين")]
    [InlineData("ar", 5, "بعد 5 أيام")]
    [InlineData("ar", -2, "قبل يومين")]
    public void A_day_within_a_week_of_today_is_put_in_words(string code, int days, string? words)
    {
        UseLanguage(code);

        Assert.Equal(words, Services.GetRequiredService<IStringLocalizer<Strings>>().NearDay(TODAY.AddDays(days), TODAY));
    }

    [Theory]
    [InlineData("en", -2, null)]
    [InlineData("en", -1, "Yesterday")]
    [InlineData("en", 0, "Today")]
    [InlineData("en", 1, "Tomorrow")]
    [InlineData("en", 2, "Thursday")]
    [InlineData("en", 6, "Monday")]
    [InlineData("en", 7, null)]
    [InlineData("ar", 1, "غدًا")]
    [InlineData("ar", 2, "الخميس")]
    public void A_day_from_yesterday_to_the_end_of_the_coming_week_has_a_name(string code, int days, string? name)
    {
        UseLanguage(code);

        Assert.Equal(name, Services.GetRequiredService<IStringLocalizer<Strings>>().DayName(TODAY.AddDays(days), TODAY));
    }

    [Theory]
    [InlineData("en", null, 0, "8 Dec")]
    [InlineData("en", null, 1, "9 Dec")]
    [InlineData("en", null, -3, "5 Dec")]
    [InlineData("en", null, 16, "24 Dec")]
    [InlineData("en", null, 40, "17 Jan")]
    [InlineData("en", null, 200, "26 Jun 2027")]
    [InlineData("en", 12, 21, "20 – 29 Dec")]
    [InlineData("en", 1, 6, "9 – 14 Dec")]
    [InlineData("en", 21, 27, "29 Dec – 4 Jan")]
    [InlineData("en", 24, 25, "1 – 2 Jan")]
    [InlineData("en", -360, 6, "13 Dec 2025 – 14 Dec 2026")]
    [InlineData("en", 16, 16, "24 Dec")]
    [InlineData("en", 16, null, "24 Dec")]
    [InlineData("en", null, null, "")]
    [InlineData("ar", null, 1, "9 ديسمبر")]
    [InlineData("ar", 12, 21, "20 – 29 ديسمبر")]
    [InlineData("ar", 21, 27, "29 ديسمبر – 4 يناير")]
    public void Dates_are_written_day_first_with_the_months_name_and_a_year_only_when_one_is_over_half_a_year_away(string code, int? start, int? end, string words)
    {
        UseLanguage(code);
        DateRange range = new(DayAfter(start), DayAfter(end));

        Assert.Equal(words, Services.GetRequiredService<IStringLocalizer<Strings>>().ShortDates(range, _calendar));
    }

    [Theory]
    [InlineData("en", 0, "Today")]
    [InlineData("en", 1, "Yesterday")]
    [InlineData("en", 2, "Earlier this week")]
    [InlineData("en", 3, "Last week")]
    [InlineData("en", 10, "November")]
    [InlineData("en", 400, "November 2025")]
    [InlineData("ar", 0, "اليوم")]
    [InlineData("ar", 1, "أمس")]
    [InlineData("ar", 2, "في وقت سابق من هذا الأسبوع")]
    [InlineData("ar", 10, "نوفمبر")]
    public void The_latest_days_have_headings_of_their_own_and_older_ones_share_their_weeks_or_months(string code, int daysAgo, string heading)
    {
        UseLanguage(code);

        Assert.Equal(heading, Services.GetRequiredService<IStringLocalizer<Strings>>().PeriodHeading(TODAY.AddDays(-daysAgo), _calendar));
    }

    private static DateOnly? DayAfter(int? days) => days is { } count ? TODAY.AddDays(count) : null;
}
