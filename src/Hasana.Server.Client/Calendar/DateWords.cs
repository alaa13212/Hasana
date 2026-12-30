using System.Globalization;
using System.Text;
using Hasana.Domain.Extensions;

namespace Hasana.Server.Client.Calendar;

/// <summary>The words a typed date may hold, in English and Arabic.</summary>
internal static class DateWords
{
    private const char ARABIC_TATWEEL = 'ـ';
    private const string ARABIC_DAY = "يوم ";
    private const string THIS = "this ";
    private const string NEXT = "next ";

    /// <summary>The words that follow a weekday of next week in Arabic, as <see cref="Fold(string)" /> leaves them.</summary>
    private static readonly string[] ARABIC_NEXT = [" القادم", " القادمة", " المقبل", " المقبلة", " التالي", " التالية"];

    private static readonly Dictionary<string, DayOfWeek> WEEKDAYS = Table(
        (DayOfWeek.Sunday, ["sun", "sunday", "الأحد", "أحد"]),
        (DayOfWeek.Monday, ["mon", "monday", "الاثنين", "اثنين"]),
        (DayOfWeek.Tuesday, ["tue", "tues", "tuesday", "الثلاثاء", "ثلاثاء"]),
        (DayOfWeek.Wednesday, ["wed", "wednesday", "الأربعاء", "أربعاء"]),
        (DayOfWeek.Thursday, ["thu", "thur", "thurs", "thursday", "الخميس", "خميس"]),
        (DayOfWeek.Friday, ["fri", "friday", "الجمعة", "جمعة"]),
        (DayOfWeek.Saturday, ["sat", "saturday", "السبت", "سبت"]));

    private static readonly Dictionary<string, int> MONTHS = Table(
        (1, ["jan", "january", "يناير"]),
        (2, ["feb", "february", "فبراير"]),
        (3, ["mar", "march", "مارس"]),
        (4, ["apr", "april", "أبريل", "إبريل"]),
        (5, ["may", "مايو"]),
        (6, ["jun", "june", "يونيو"]),
        (7, ["jul", "july", "يوليو"]),
        (8, ["aug", "august", "أغسطس"]),
        (9, ["sep", "sept", "september", "سبتمبر"]),
        (10, ["oct", "october", "أكتوبر"]),
        (11, ["nov", "november", "نوفمبر"]),
        (12, ["dec", "december", "ديسمبر"]));

    private static readonly Dictionary<string, NamedDay> NAMED_DAYS = Table(
        (NamedDay.Today, ["today", "اليوم"]),
        (NamedDay.Tomorrow, ["tomorrow", "غدًا"]),
        (NamedDay.NextWeek, ["next week", "الأسبوع التالي", "الأسبوع القادم", "الأسبوع المقبل"]));

    /// <summary>The words that lead to the day something is due, as <see cref="Fold(string)" /> leaves them.</summary>
    public static IReadOnlySet<string> LeadingWords { get; } = new[] { "by", "on", "due", "في", "بحلول" }.Select(Fold).ToHashSet();

    /// <summary>The words that stand between the two days of a range, each as <see cref="Fold(string)" /> leaves it.</summary>
    public static IReadOnlyList<string> RangeMarks { get; } = ["-", " to ", Fold(" إلى ", false), Fold(" حتى ", false)];

    /// <summary><paramref name="text" /> as the words here are written: lowercase, with Western digits, plain dashes, one space between words, and without vowel signs, commas or hamzas on an alif.</summary>
    public static string Fold(string text) => Fold(text, true);

    /// <summary>The weekday <paramref name="folded" /> names, "this" before it or not; null for none.</summary>
    public static DayOfWeek? WeekdayOf(string folded) => PlainWeekdayOf(IsThis(folded) ? folded[THIS.Length..] : folded);

    /// <summary>Whether "this" stands before the day <paramref name="folded" /> names.</summary>
    public static bool IsThis(string folded) => folded.StartsWith(THIS, StringComparison.Ordinal);

    /// <summary>The weekday of next week <paramref name="folded" /> names, such as "next friday"; null for none.</summary>
    public static DayOfWeek? NextWeekdayOf(string folded)
    {
        if (folded.StartsWith(NEXT, StringComparison.Ordinal))
            return PlainWeekdayOf(folded[NEXT.Length..]);

        return ARABIC_NEXT.FirstOrDefault(word => folded.EndsWith(word, StringComparison.Ordinal)) is { } next ? PlainWeekdayOf(folded[..^next.Length]) : null;
    }

    /// <summary>The number of the month <paramref name="folded" /> names, from 1; null for none.</summary>
    public static int? MonthOf(string folded) => MONTHS.TryGetValue(folded, out int month) ? month : null;

    /// <summary>The day near today <paramref name="folded" /> names; null for none.</summary>
    public static NamedDay? NamedDayOf(string folded) => NAMED_DAYS.TryGetValue(folded, out NamedDay day) ? day : null;

    private static DayOfWeek? PlainWeekdayOf(string folded) =>
        WEEKDAYS.TryGetValue(folded.StartsWith(ARABIC_DAY, StringComparison.Ordinal) ? folded[ARABIC_DAY.Length..] : folded, out DayOfWeek day) ? day : null;

    private static Dictionary<string, T> Table<T>(params (T Value, string[] Words)[] rows) =>
        rows.SelectMany(row => row.Words, (row, word) => (Word: Fold(word), row.Value)).DistinctBy(entry => entry.Word).ToDictionary(entry => entry.Word, entry => entry.Value);

    private static string Fold(string text, bool shouldTrim)
    {
        StringBuilder folded = new();
        foreach (char character in text.ToLowerInvariant())
        {
            if (character == ARABIC_TATWEEL || CharUnicodeInfo.GetUnicodeCategory(character) is UnicodeCategory.NonSpacingMark or UnicodeCategory.Format)
                continue;

            char plain = Plain(character);
            if (plain != ' ' || folded.Length == 0 || folded[^1] != ' ')
                folded.Append(plain);
        }

        return shouldTrim ? folded.ToString().Trim() : folded.ToString();
    }

    private static char Plain(char character) => character switch
    {
        'أ' or 'إ' or 'آ' => 'ا',
        '–' or '—' => '-',
        ',' or '،' => ' ',
        _ when char.IsWhiteSpace(character) => ' ',
        _ => character.ToWesternDigit(),
    };
}
