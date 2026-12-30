namespace Hasana.Domain.DailyRoutines;

/// <summary>When the Daily routine reminds those with something left; the value is how many minutes before the deadline.</summary>
public enum DailyRoutineReminder
{
    /// <summary>Never.</summary>
    None = 0,

    QuarterHour = 15,

    HalfHour = 30,

    Hour = 60,
}
