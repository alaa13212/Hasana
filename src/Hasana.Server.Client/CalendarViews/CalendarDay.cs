using Hasana.Server.Client.Timelines;

namespace Hasana.Server.Client.CalendarViews;

/// <summary>One day of a Calendar view.</summary>
/// <param name="Tasks">The tasks that run on the day and what the reader owes by it, those of several days first and then in the calendar's order.</param>
/// <param name="HiddenCount">How many of them the day has no room to show.</param>
public sealed record CalendarDay(DateOnly Date, IReadOnlyList<TimelineTask> Tasks, int HiddenCount)
{
    /// <summary>The project's start date and Target finish when they fall on the day.</summary>
    public IReadOnlyList<TimelineLine> Flags { get; init; } = [];

    /// <summary>Whether the day belongs to the month before or after the one shown.</summary>
    public bool IsOutside { get; init; }

    public bool IsDayOff { get; init; }

    public bool IsToday { get; init; }

    /// <summary>The classes that shade a day off, dim a day of another month and mark today.</summary>
    public string Class
    {
        get
        {
            (bool Is, string Class)[] states = [(IsDayOff, "is-off"), (IsOutside, "is-outside"), (IsToday, "is-today")];
            return string.Join(' ', states.Where(state => state.Is).Select(state => state.Class));
        }
    }
}
