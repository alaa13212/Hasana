using Hasana.Domain.Calendar;

namespace Hasana.Server.Client.Timelines;

/// <summary>Which days a Timeline shows and where each stands, in pixels from the chart's left edge.</summary>
public sealed record TimelineScale
{
    /// <summary>How many years from today a Timeline reaches at most, either way, and the longest a task runs before its dates count as mistyped.</summary>
    public const int MAX_YEARS = 3;

    /// <summary>The fewest days shown before the first date and before today.</summary>
    private const int DAYS_BEFORE = 7;

    /// <summary>The fewest pixels shown before the first date and before today.</summary>
    private const int ROOM_BEFORE = 180;

    /// <summary>How many days before today the chart opens.</summary>
    private const int OPENING_DAYS_BEFORE_TODAY = 5;

    /// <summary>The fewest pixels shown after today.</summary>
    private const int ROOM_AFTER_TODAY = 2400;

    /// <summary>The fewest pixels shown after the last date.</summary>
    private const int ROOM_AFTER_LAST = 480;

    private const int DAY_WIDTH_IN_DAYS = 34;
    private const int DAY_WIDTH_IN_WEEKS = 14;
    private const int DAY_WIDTH_IN_MONTHS = 5;

    private readonly WorkingCalendar _calendar;
    private readonly DateOnly _earliest;
    private readonly DateOnly _latest;
    private readonly DateOnly _last;

    /// <summary>How closely the chart shows time.</summary>
    public TimelineZoom Zoom { get; }

    /// <summary>The width of one day.</summary>
    public int DayWidth { get; }

    /// <summary>The first day shown, on which a week starts.</summary>
    public DateOnly First { get; }

    /// <summary>The first day a date may be dragged to: the first shown that is in reach.</summary>
    public DateOnly FirstInReach => Within(First);

    /// <summary>The last day a date may be dragged to: the last shown that is in reach.</summary>
    public DateOnly LastInReach => Within(_last);

    /// <summary>The width of every day shown.</summary>
    public int Width => OffsetOf(_last.AddDays(1));

    /// <summary>Where the chart opens, a few days before today.</summary>
    public int Opening => OffsetOf(_calendar.Today.AddDays(-OPENING_DAYS_BEFORE_TODAY));

    /// <summary>The middle of today.</summary>
    public int Today => MiddleOf(_calendar.Today);

    /// <summary>The non-working days of a week, counted from 0 on the day the chart starts on.</summary>
    public IEnumerable<int> DaysOff => Enumerable.Range(0, WorkingCalendar.DAYS_IN_WEEK).Where(day => !_calendar.IsWorkingDay(First.AddDays(day)));

    /// <summary>The months shown, or the years when zoomed to months.</summary>
    public IEnumerable<TimelineSpan> Upper => Zoom == TimelineZoom.Months ? Split(day => new DateOnly(day.Year + 1, 1, 1)) : Split(NextMonth);

    /// <summary>The days, weeks or months shown, whichever the zoom names.</summary>
    public IEnumerable<TimelineSpan> Lower => Zoom switch
    {
        TimelineZoom.Days => Split(day => day.AddDays(1)),
        TimelineZoom.Weeks => Split(day => day.AddDays(WorkingCalendar.DAYS_IN_WEEK)),
        _ => Split(NextMonth),
    };

    /// <summary>The scale at <paramref name="zoom" /> that shows today and <paramref name="dates" />, those out of reach at the ends of its reach.</summary>
    public TimelineScale(WorkingCalendar calendar, TimelineZoom zoom, IEnumerable<DateOnly> dates)
    {
        _calendar = calendar;
        Zoom = zoom;
        DayWidth = zoom switch
        {
            TimelineZoom.Days => DAY_WIDTH_IN_DAYS,
            TimelineZoom.Weeks => DAY_WIDTH_IN_WEEKS,
            _ => DAY_WIDTH_IN_MONTHS,
        };
        DateOnly today = calendar.Today;
        _earliest = today.AddYears(-MAX_YEARS);
        _latest = today.AddYears(MAX_YEARS);
        List<DateOnly> shown = dates.Select(Within).Append(today).ToList();
        First = calendar.StartOfWeek(shown.Min().AddDays(-Math.Max(DAYS_BEFORE, ROOM_BEFORE / DayWidth)));
        _last = DateOnly.FromDayNumber(Math.Max(today.DayNumber + ROOM_AFTER_TODAY / DayWidth, shown.Max().DayNumber + ROOM_AFTER_LAST / DayWidth));
    }

    /// <summary>Whether the chart may reach <paramref name="day" />, which is too far from today otherwise.</summary>
    public bool IsInReach(DateOnly day) => Within(day) == day;

    /// <summary>Whether <paramref name="day" /> is before today.</summary>
    public bool HasPassed(DateOnly day) => day < _calendar.Today;

    /// <summary>The day numbered <paramref name="dayNumber" />, or the nearest one a date may be dragged to.</summary>
    public DateOnly NearestInReach(int dayNumber) => DateOnly.FromDayNumber(Math.Clamp(dayNumber, FirstInReach.DayNumber, LastInReach.DayNumber));

    /// <summary>The left edge of <paramref name="day" />, or of the nearest day in reach.</summary>
    public int StartOf(DateOnly day) => OffsetOf(Within(day));

    /// <summary>The right edge of <paramref name="day" />, or of the nearest day in reach.</summary>
    public int EndOf(DateOnly day) => StartOf(day) + DayWidth;

    /// <summary>The middle of <paramref name="day" />, or of the nearest day in reach.</summary>
    public int MiddleOf(DateOnly day) => StartOf(day) + DayWidth / 2;

    /// <summary>How many pixels further right each day stands than on <paramref name="other" />, a scale at the same zoom.</summary>
    public int ShiftFrom(TimelineScale other) => OffsetOf(other.First);

    private static DateOnly NextMonth(DateOnly day) => new DateOnly(day.Year, day.Month, 1).AddMonths(1);

    private DateOnly Within(DateOnly day) => day < _earliest ? _earliest : day > _latest ? _latest : day;

    private int OffsetOf(DateOnly day) => (day.DayNumber - First.DayNumber) * DayWidth;

    /// <summary>The days shown cut into spans, each ending where <paramref name="next" /> says the one after it starts.</summary>
    private IEnumerable<TimelineSpan> Split(Func<DateOnly, DateOnly> next)
    {
        DateOnly end = _last.AddDays(1);
        for (DateOnly day = First; day < end;)
        {
            DateOnly after = next(day) < end ? next(day) : end;
            yield return new TimelineSpan(day, OffsetOf(day), OffsetOf(after) - OffsetOf(day), day <= _calendar.Today && _calendar.Today < after);
            day = after;
        }
    }
}
