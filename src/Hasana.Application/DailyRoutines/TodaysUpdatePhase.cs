namespace Hasana.Application.DailyRoutines;

/// <summary>What a person can do with Today's update now.</summary>
public enum TodaysUpdatePhase
{
    /// <summary>Nothing: they have no Daily routine with this step now.</summary>
    None,

    /// <summary>Nothing: they skipped today's routine and had saved no text.</summary>
    Skipped,

    /// <summary>Write it.</summary>
    ToWrite,

    /// <summary>Read, change and save again what they saved.</summary>
    Saved,

    /// <summary>Only read what they saved.</summary>
    ReadOnly,
}
