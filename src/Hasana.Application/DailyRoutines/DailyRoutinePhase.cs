namespace Hasana.Application.DailyRoutines;

/// <summary>What a person's screen shows of their Daily routine now.</summary>
public enum DailyRoutinePhase
{
    /// <summary>Nothing: they have no routine now, or none for the rest of the day.</summary>
    None,

    /// <summary>The steps, of which some are left.</summary>
    Open,

    /// <summary>That every step is done, found by this very read.</summary>
    JustFinished,

    /// <summary>Nothing, or that every step is done where the steps showed until now.</summary>
    Finished,
}
