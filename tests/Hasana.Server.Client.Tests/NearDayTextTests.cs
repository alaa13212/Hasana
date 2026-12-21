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
}
