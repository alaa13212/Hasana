namespace Hasana.Application.DailyRoutines;

/// <summary>What a person's screen shows of their Daily routine now.</summary>
public enum DailyRoutinePhase
{
    /// <summary>Nothing: they have no routine now, or none for the rest of the day.</summary>
    None,

    /// <summary>The steps, of which some are left.</summary>
    Open,

    /// <summary>That every step is done, which no screen has told them yet.</summary>
    FinishedUnsaid,

    /// <summary>Nothing more: every step is done, and a screen told them.</summary>
    Finished,
}
