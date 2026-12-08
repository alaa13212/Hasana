using System.Globalization;

namespace Hasana.Server.Client.Localisation;

/// <summary>
/// Chooses the interface language and builds its culture: Western digits and the Gregorian calendar for every language.
/// </summary>
public static class Language
{
    public const string ENGLISH = "en";
    public const string ARABIC = "ar";

    /// <summary>The <c>localStorage</c> key that holds the language a member picked.</summary>
    public const string STORAGE_KEY = "hasana.language";

    /// <summary>Dates read like 8 Dec 2026 in English and 8 ديسمبر 2026 in Arabic.</summary>
    public const string SHORT_DATE_PATTERN = "d MMM yyyy";

    /// <summary>A language is listed only when it translates at least this share of the English strings.</summary>
    public const double MINIMUM_COVERAGE = 0.8;

    // ponytail: the workspace default becomes an organisation setting with the Setup page (#7); English until then.
    public const string WORKSPACE_DEFAULT = ENGLISH;

    /// <summary>The languages offered to members; LanguageTests holds each to <see cref="MINIMUM_COVERAGE"/>.</summary>
    public static readonly string[] LISTED = [ENGLISH, ARABIC];

    /// <summary>The member's pick, else the browser's language, else the workspace default.</summary>
    public static string Resolve(string? picked, CultureInfo browser, string workspaceDefault)
    {
        if (picked is not null && LISTED.Contains(picked))
            return picked;

        string browserLanguage = browser.TwoLetterISOLanguageName;
        return LISTED.Contains(browserLanguage) ? browserLanguage : workspaceDefault;
    }

    public static CultureInfo CreateCulture(string language)
    {
        CultureInfo culture = new(language);
        culture.DateTimeFormat.Calendar = new GregorianCalendar();
        culture.DateTimeFormat.ShortDatePattern = SHORT_DATE_PATTERN;
        // Arabic's own separators (1٬234٫5) belong with Arabic-Indic digits; with Western digits it writes 1,234.5.
        culture.NumberFormat = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
        return culture;
    }

    /// <summary>The HTML <c>dir</c> value for a culture.</summary>
    public static string Direction(CultureInfo culture) => culture.TextInfo.IsRightToLeft ? "rtl" : "ltr";
}
