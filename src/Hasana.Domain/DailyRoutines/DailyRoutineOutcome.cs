namespace Hasana.Domain.DailyRoutines;

/// <summary>How a person's Daily routine stands on its day.</summary>
public enum DailyRoutineOutcome
{
    /// <summary>Something is left to do.</summary>
    Open,

    /// <summary>Nothing was left when the person first opened Hasana that day.</summary>
    NothingLeft,

    /// <summary>Every step was done.</summary>
    Finished,

    /// <summary>The person skipped it.</summary>
    Skipped,
}
