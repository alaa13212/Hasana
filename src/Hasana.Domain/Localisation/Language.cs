using System.Globalization;
using System.Text.Json.Serialization;
using Hasana.Domain.Extensions;

namespace Hasana.Domain.Localisation;

/// <summary>An interface language Hasana offers its members.</summary>
[JsonConverter(typeof(LanguageJsonConverter))]
public sealed class Language
{
    private const char TAG_SEPARATOR = '-';
    private const string SHORT_DATE_PATTERN = "d MMM yyyy";

    /// <summary>The number of the .NET percent pattern "n%", and of "-n%" for negative numbers.</summary>
    private const int PERCENT_AFTER_NUMBER = 1;

    public static readonly Language ENGLISH = new("en");
    public static readonly Language ARABIC = new("ar");

    /// <summary>The language for a member whose browser asks for none of the listed ones.</summary>
    public static readonly Language WORKSPACE_DEFAULT = ENGLISH;

    /// <summary>The languages members can pick.</summary>
    public static readonly IReadOnlyList<Language> LISTED = [ENGLISH, ARABIC];

    /// <summary>The language of the current UI culture.</summary>
    public static Language Current => FromTag(CultureInfo.CurrentUICulture.Name) ?? WORKSPACE_DEFAULT;

    private readonly Lazy<CultureInfo> _culture;

    /// <summary>The two-letter ISO code, such as ar.</summary>
    public string Code { get; }

    /// <summary>The language's name written in itself, such as العربية.</summary>
    public string NativeName => CultureInfo.GetCultureInfo(Code).NativeName;

    public TextDirection Direction => CultureInfo.GetCultureInfo(Code).TextInfo.IsRightToLeft ? TextDirection.Rtl : TextDirection.Ltr;

    /// <summary>The HTML <c>dir</c> value of <see cref="Direction" />.</summary>
    public string HtmlDirection => Direction.ToHtmlDirection();

    private Language(string code)
    {
        Code = code;
        _culture = new Lazy<CultureInfo>(() => BuildCulture(code));
    }

    /// <summary>The listed language with this code, or null.</summary>
    public static Language? Find(string? code) => LISTED.FirstOrDefault(language => language.Code == code);

    /// <summary>The listed language a language tag such as ar-SA names, or null.</summary>
    public static Language? FromTag(string? tag) => Find(tag?.Split(TAG_SEPARATOR)[0].ToLowerInvariant());

    /// <summary>The member's pick, else the browser's language; null when neither is a listed one.</summary>
    public static Language? Resolve(string? picked, CultureInfo browser) => Find(picked) ?? FromTag(browser.Name);

    /// <summary>
    /// The culture this language formats with: the Gregorian calendar, short dates with the day first and the month's name, and Western digits with a hyphen before a negative number, a point for
    /// decimals, a comma between thousands and % right after the number. Platforms' culture data disagree on these, so they are set here. Every call answers the same read-only culture.
    /// </summary>
    public CultureInfo CreateCulture() => _culture.Value;

    /// <summary>Makes this language the culture of the running app.</summary>
    public void Apply()
    {
        CultureInfo culture = CreateCulture();
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }

    public override string ToString() => Code;

    private static CultureInfo BuildCulture(string code)
    {
        CultureInfo culture = new(code);
        culture.DateTimeFormat.Calendar = new GregorianCalendar();
        culture.NumberFormat.NativeDigits = CultureInfo.InvariantCulture.NumberFormat.NativeDigits;
        culture.NumberFormat.DigitSubstitution = DigitShapes.None;
        culture.NumberFormat.NegativeSign = "-";
        culture.NumberFormat.NumberDecimalSeparator = ".";
        culture.NumberFormat.NumberGroupSeparator = ",";
        culture.NumberFormat.PercentDecimalSeparator = ".";
        culture.NumberFormat.PercentGroupSeparator = ",";
        culture.NumberFormat.PercentSymbol = "%";
        culture.NumberFormat.PercentPositivePattern = PERCENT_AFTER_NUMBER;
        culture.NumberFormat.PercentNegativePattern = PERCENT_AFTER_NUMBER;
        culture.NumberFormat.CurrencyDecimalSeparator = ".";
        culture.NumberFormat.CurrencyGroupSeparator = ",";
        culture.DateTimeFormat.ShortDatePattern = SHORT_DATE_PATTERN;
        culture.NumberFormat = NumberFormatInfo.ReadOnly(culture.NumberFormat);
        culture.DateTimeFormat = DateTimeFormatInfo.ReadOnly(culture.DateTimeFormat);
        return CultureInfo.ReadOnly(culture);
    }
}
