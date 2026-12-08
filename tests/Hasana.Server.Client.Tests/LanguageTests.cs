using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Hasana.Server.Client.Tests;

public sealed class LanguageTests
{
    private static readonly ResourceManager RESOURCES = new(typeof(Strings).FullName!, typeof(Strings).Assembly);

    [Theory]
    [InlineData(Language.ARABIC, "en-US", Language.ARABIC)]
    [InlineData(null, "ar-SA", Language.ARABIC)]
    [InlineData(null, "en-GB", Language.ENGLISH)]
    [InlineData(null, "fr-FR", Language.WORKSPACE_DEFAULT)]
    [InlineData("fr", "fr-FR", Language.WORKSPACE_DEFAULT)]
    public void The_members_pick_wins_then_the_browser_then_the_workspace_default(string? picked, string browser, string expected) =>
        Assert.Equal(expected, Language.Resolve(picked, CultureInfo.GetCultureInfo(browser), Language.WORKSPACE_DEFAULT));

    [Fact]
    public void English_dates_read_like_8_Dec_2026() =>
        Assert.Equal("8 Dec 2026", new DateOnly(2026, 12, 8).ToString("d", Language.CreateCulture(Language.ENGLISH)));

    [Theory]
    [MemberData(nameof(LocalisedContext.LANGUAGES), MemberType = typeof(LocalisedContext))]
    public void Every_language_writes_Western_digits_and_Gregorian_dates(string language)
    {
        CultureInfo culture = Language.CreateCulture(language);

        string date = new DateOnly(2026, 12, 8).ToString("d", culture);
        string number = 1234.5.ToString("N1", culture);

        Assert.IsType<GregorianCalendar>(culture.DateTimeFormat.Calendar);
        Assert.Matches(@"^8 \D+ 2026$", date);
        Assert.Equal("1,234.5", number);
        Assert.DoesNotMatch(new Regex(@"[\u0660-\u0669\u06F0-\u06F9]"), date + number);
    }

    [Theory]
    [MemberData(nameof(LocalisedContext.LANGUAGES), MemberType = typeof(LocalisedContext))]
    public void A_language_is_listed_only_when_it_translates_enough(string language)
    {
        HashSet<string> english = Keys(CultureInfo.InvariantCulture);
        HashSet<string> translated = Keys(CultureInfo.GetCultureInfo(language));

        double coverage = (double)translated.Intersect(english).Count() / english.Count;

        Assert.True(coverage >= Language.MINIMUM_COVERAGE, $"{language} translates {coverage:P0} of the English strings.");
    }

    [Fact]
    public void A_string_with_no_translation_falls_back_to_English()
    {
        ResourceManagerStringLocalizerFactory factory = new(Options.Create(new LocalizationOptions()), NullLoggerFactory.Instance);
        IStringLocalizer localizer = factory.Create(typeof(Strings));
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr");

        LocalizedString language = localizer["Language"];

        Assert.False(language.ResourceNotFound);
        Assert.Equal("Language", language.Value);
    }

    private static HashSet<string> Keys(CultureInfo culture)
    {
        ResourceSet? set = RESOURCES.GetResourceSet(culture, createIfNotExists: true, tryParents: false);
        return set is null ? [] : set.Cast<DictionaryEntry>().Select(entry => (string)entry.Key).ToHashSet();
    }
}
