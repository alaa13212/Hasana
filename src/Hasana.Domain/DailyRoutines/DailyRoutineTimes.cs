namespace Hasana.Domain.DailyRoutines;

/// <summary>The times of a day of the Daily routine, in the organisation's time zone: it begins at <paramref name="ReminderHour" />, and <paramref name="Reminder" /> says how long before <paramref name="Deadline" /> it reminds.</summary>
public readonly record struct DailyRoutineTimes(int ReminderHour, TimeOnly Deadline, DailyRoutineReminder Reminder)
{
    /// <summary>How long before the deadline the reminder goes out; null for no reminder.</summary>
    public TimeSpan? Warning => Reminder == DailyRoutineReminder.None ? null : TimeSpan.FromMinutes((int)Reminder);

    /// <summary>When the reminder goes out; null for no reminder.</summary>
    public TimeOnly? RemindsAt => Warning is { } warning ? Deadline.Add(-warning) : null;

    /// <summary>Whether the reminder, or the deadline when there is none, comes after the routine begins.</summary>
    public bool IsPossible => Deadline.ToTimeSpan() - (Warning ?? TimeSpan.Zero) > TimeSpan.FromHours(ReminderHour);
}
