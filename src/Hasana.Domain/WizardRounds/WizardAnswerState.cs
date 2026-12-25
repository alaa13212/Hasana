namespace Hasana.Domain.WizardRounds;

/// <summary>How an answers file says a question was left.</summary>
public enum WizardAnswerState
{
    /// <summary>By an option, the winner of a bracket or a number.</summary>
    Answered,

    /// <summary>In the person's own words.</summary>
    Typed,

    /// <summary>By its options in order.</summary>
    Ranked,

    /// <summary>Row by row, each row answered or not.</summary>
    Table,

    Open,

    /// <summary>A follow-up that the answer above did not open.</summary>
    NotNeeded,
}
