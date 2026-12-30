using System.Collections;
using System.Globalization;
using System.Resources;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Settings;
using Hasana.Domain.Localisation;
using Hasana.Domain.Comments;
using Hasana.Domain.Organisations;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Hasana.Server.Client.Tests;

public sealed class LanguageTests
{
    private const double MINIMUM_COVERAGE = 0.8;
    private const string ARABIC_INDIC_DIGITS = @"[٠-٩۰-۹]";
    private const string OTHER_WORDS_FOR_WORKSPACE_ADMIN = "مشرف|مدير[^ ]* (?:ل|على )?مساحة";
    private const string OTHER_WORD_FOR_ORGANISATION = "مؤسسة";
    private const string WORD_FOR_INBOX = @"\b[^\Wم]*وارد\b";

    private static readonly ResourceManager RESOURCES = new(typeof(Strings).FullName!, typeof(Strings).Assembly);

    [Theory]
    [InlineData("ar", "en-US", "ar")]
    [InlineData(null, "ar-SA", "ar")]
    [InlineData(null, "en-GB", "en")]
    [InlineData(null, "fr-FR", null)]
    [InlineData("fr", "fr-FR", null)]
    public void The_members_pick_wins_then_the_browser(string? picked, string browser, string? expected) =>
        Assert.Equal(expected, Language.Resolve(picked, CultureInfo.GetCultureInfo(browser))?.Code);

    [Fact]
    public void The_workspace_default_is_English() =>
        Assert.Same(Language.ENGLISH, Language.WORKSPACE_DEFAULT);

    [Theory]
    [InlineData("en", TextDirection.Ltr, "ltr")]
    [InlineData("ar", TextDirection.Rtl, "rtl")]
    public void Each_language_knows_its_direction(string code, TextDirection direction, string htmlDirection)
    {
        Language language = Language.Find(code)!;

        Assert.Equal(direction, language.Direction);
        Assert.Equal(htmlDirection, language.HtmlDirection);
    }

    [Theory]
    [InlineData("en", "8 Dec 2026")]
    [InlineData("ar", "8 ديسمبر 2026")]
    public void A_short_date_has_the_day_first_and_the_months_name_with_or_without_its_time(string code, string date)
    {
        CultureInfo culture = Language.Find(code)!.CreateCulture();

        Assert.Equal(date, new DateOnly(2026, 12, 8).ToString("d", culture));
        Assert.StartsWith($"{date} ", new DateTime(2026, 12, 8, 15, 0, 0).ToString("g", culture));
    }

    [Theory]
    [MemberData(nameof(LocalisedContextBase.LANGUAGES), MemberType = typeof(LocalisedContextBase))]
    public void Every_language_writes_Western_digits_and_Gregorian_dates(string code)
    {
        CultureInfo culture = Language.Find(code)!.CreateCulture();

        string date = new DateOnly(2026, 12, 8).ToString("d", culture);
        string number = 1234.5.ToString("N1", culture);

        Assert.IsType<GregorianCalendar>(culture.DateTimeFormat.Calendar);
        Assert.Contains("2026", date);
        Assert.Contains("234", number);
        Assert.DoesNotMatch(ARABIC_INDIC_DIGITS, date + number);
    }

    [Theory]
    [MemberData(nameof(LocalisedContextBase.LANGUAGES), MemberType = typeof(LocalisedContextBase))]
    public void Every_language_writes_the_same_number_separators_and_percentages_on_every_platform(string code)
    {
        CultureInfo culture = Language.Find(code)!.CreateCulture();

        NumberFormatInfo format = culture.NumberFormat;

        Assert.Equal("1,000.4", 1000.4.ToString("N1", culture));
        Assert.Equal("20%", 0.2.ToString("P0", culture));
        Assert.Equal("-5", (-5).ToString("N0", culture));
        Assert.Equal((".", ","), (format.PercentDecimalSeparator, format.PercentGroupSeparator));
        Assert.Equal((".", ","), (format.CurrencyDecimalSeparator, format.CurrencyGroupSeparator));
    }

    [Theory]
    [MemberData(nameof(LocalisedContextBase.LANGUAGES), MemberType = typeof(LocalisedContextBase))]
    public void A_language_keeps_one_culture_that_nobody_can_change(string code)
    {
        CultureInfo culture = Language.Find(code)!.CreateCulture();

        Assert.Same(culture, Language.Find(code)!.CreateCulture());
        Assert.True(culture.IsReadOnly);
        Assert.Throws<InvalidOperationException>(() => culture.NumberFormat.NegativeSign = "~");
        Assert.Throws<InvalidOperationException>(() => culture.DateTimeFormat.ShortDatePattern = "yyyy");
    }

    [Theory]
    [MemberData(nameof(LocalisedContextBase.LANGUAGES), MemberType = typeof(LocalisedContextBase))]
    public void A_language_is_listed_only_when_it_translates_enough(string code)
    {
        HashSet<string> english = Keys(CultureInfo.InvariantCulture);
        HashSet<string> translated = Keys(CultureInfo.GetCultureInfo(code));

        double coverage = (double)translated.Intersect(english).Count() / english.Count;

        Assert.True(coverage >= MINIMUM_COVERAGE, $"{code} translates {coverage:P0} of the English strings.");
    }

    [Fact]
    public void Every_shown_enum_value_has_its_own_words_in_English_and_Arabic()
    {
        AssertEveryValueHasWords<Refusal>();
        AssertEveryValueHasWords<OrganisationSetting>();
        AssertEveryValueHasWords<TeamRole>();
        AssertEveryValueHasWords<WorkStatus>();
        AssertEveryValueHasWords<ProjectKind>();
        AssertEveryValueHasWords<TaskFilter>();
        AssertEveryValueHasWords<SearchPlace>();
        AssertEveryValueHasWords<EditorFormat>();
        AssertEveryValueHasWords<TeamSource>();
        AssertEveryValueHasWords<MentionKind>();
    }

    [Theory]
    [MemberData(nameof(LocalisedContextBase.LANGUAGES), MemberType = typeof(LocalisedContextBase))]
    public void No_preset_may_take_the_name_Other_has_in_any_listed_language(string code) =>
        Assert.Contains(RESOURCES.GetString("OtherReason", CultureInfo.GetCultureInfo(code)), OrganisationSettings.OTHER_REASON_NAMES);

    [Fact]
    public void Arabic_has_one_word_for_the_workspace_admin_and_one_for_the_Organisation() =>
        Assert.All(ArabicTexts(), text =>
        {
            Assert.DoesNotMatch(OTHER_WORDS_FOR_WORKSPACE_ADMIN, text.Arabic);
            if (!text.Key.Contains("GitHub", StringComparison.Ordinal))
                Assert.DoesNotContain(OTHER_WORD_FOR_ORGANISATION, text.Arabic, StringComparison.Ordinal);
        });

    [Fact]
    public void Arabic_keeps_the_word_of_the_Inbox_from_the_Intake() =>
        Assert.All(ArabicTexts().Where(text => !text.English.Contains("Inbox", StringComparison.Ordinal)), text => Assert.DoesNotMatch(WORD_FOR_INBOX, text.Arabic));

    [Fact]
    public void An_Arabic_string_with_no_translation_falls_back_to_English()
    {
        ResourceManagerStringLocalizerFactory factory = new(Options.Create(new LocalizationOptions()), NullLoggerFactory.Instance);
        IStringLocalizer localizer = factory.Create(typeof(FallbackStrings));
        CultureInfo.CurrentUICulture = Language.ARABIC.CreateCulture();

        LocalizedString translated = localizer["Translated"];
        LocalizedString missing = localizer["EnglishOnly"];

        Assert.Equal("مترجم", translated.Value);
        Assert.False(missing.ResourceNotFound);
        Assert.Equal("English only", missing.Value);
    }

    private static List<(string Key, string English, string Arabic)> ArabicTexts()
    {
        CultureInfo arabic = CultureInfo.GetCultureInfo(Language.ARABIC.Code);
        return Keys(arabic).Select(key => (key, RESOURCES.GetString(key, CultureInfo.InvariantCulture) ?? string.Empty, RESOURCES.GetString(key, arabic)!)).ToList();
    }

    private static HashSet<string> Keys(CultureInfo culture)
    {
        ResourceSet? set = RESOURCES.GetResourceSet(culture, createIfNotExists: true, tryParents: false);
        return set is null ? [] : set.Cast<DictionaryEntry>().Select(entry => (string)entry.Key).ToHashSet();
    }

    private static void AssertEveryValueHasWords<TEnum>() where TEnum : struct, Enum
    {
        HashSet<string> english = Keys(CultureInfo.InvariantCulture);
        HashSet<string> arabic = Keys(CultureInfo.GetCultureInfo(Language.ARABIC.Code));

        Assert.All(Enum.GetValues<TEnum>().Select(EnumStringExtensions.KeyOf), key =>
        {
            Assert.Contains(key, english);
            Assert.Contains(key, arabic);
        });
    }
}
