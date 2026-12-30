namespace Hasana.Application.DailyRoutines;

/// <summary>Today's deadline: its time in the organisation's time zone, how long it is until then, zero or less once it passed, and how long before it the ring warns, null for never.</summary>
public sealed record DailyRoutineDeadline(TimeOnly Time, TimeSpan Left, TimeSpan? Warning);
