using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Tests;

public sealed class NearDayTextTests : LocalisedContextBase
{
    private static readonly DateOnly TODAY = new(2026, 12, 8);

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
    [InlineData("en", null, 0, "Today")]
    [InlineData("en", null, -1, "Yesterday")]
    [InlineData("en", null, 3, "Friday")]
    [InlineData("en", null, -3, "5 Dec")]
    [InlineData("en", null, 16, "24 Dec")]
    [InlineData("en", null, 40, "17 Jan")]
    [InlineData("en", null, 200, "26 Jun 2027")]
    [InlineData("en", 12, 21, "20 – 29 Dec")]
    [InlineData("en", 1, 6, "Tomorrow – Mon")]
    [InlineData("en", 21, 27, "29 Dec – 4 Jan")]
    [InlineData("en", 16, null, "24 Dec")]
    [InlineData("en", null, null, "")]
    [InlineData("ar", null, 1, "غدًا")]
    [InlineData("ar", null, 3, "الجمعة")]
    [InlineData("ar", 12, 21, "20 – 29 ديسمبر")]
    public void Dates_are_told_on_one_short_line(string code, int? start, int? end, string words)
    {
        UseLanguage(code);
        DateRange range = new(DayAfter(start), DayAfter(end));

        Assert.Equal(words, Services.GetRequiredService<IStringLocalizer<Strings>>().ShortDates(range, TODAY));
    }

    private static DateOnly? DayAfter(int? days) => days is { } count ? TODAY.AddDays(count) : null;
}
