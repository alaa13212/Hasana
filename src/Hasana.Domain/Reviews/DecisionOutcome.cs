namespace Hasana.Domain.Reviews;

/// <summary>What a decider answers a round of a Decision request with.</summary>
public enum DecisionOutcome
{
    /// <summary>One of the options is picked.</summary>
    OptionPicked,

    /// <summary>The decider writes the answer.</summary>
    Answered,

    /// <summary>None of the options will do; the Author revises and asks again.</summary>
    RevisionAsked,

    /// <summary>The proposal is declined, which is the decision.</summary>
    Declined,
}
