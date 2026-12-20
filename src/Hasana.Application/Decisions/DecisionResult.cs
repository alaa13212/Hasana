using Hasana.Domain.Reviews;

namespace Hasana.Application.Decisions;

/// <summary>What a decider answered in one round; <paramref name="Comment" /> is what they said beside picking, declining or sending back.</summary>
/// <param name="Picked">The name of the option picked, or the answer written; empty for a proposal declined or sent back.</param>
/// <param name="Names">The Review type's own words for sending back and declining; null for Hasana's.</param>
public sealed record DecisionResult(DecisionOutcome Outcome, string Picked, string Comment, DecisionNames? Names)
{
    /// <summary>The result of an answered <paramref name="round" />.</summary>
    public static DecisionResult From(DecisionRoundView round) =>
        Of(new DecisionResult(round.Outcome!.Value, NameOfChosen(round), round.Answer, round.Names));

    /// <summary>The result of an answered <paramref name="round" /> read with its chosen option and its request.</summary>
    public static DecisionResult From(DecisionRound round) =>
        Of(new DecisionResult(round.Outcome!.Value, round.Options.FirstOrDefault(option => option.IsChosen)?.Name ?? string.Empty, round.Answer, round.Request.Outcomes));

    private static string NameOfChosen(DecisionRoundView round) => round.Options.FirstOrDefault(option => option.IsChosen)?.Name ?? string.Empty;

    /// <summary>A written answer is what was picked, not a comment on it.</summary>
    private static DecisionResult Of(DecisionResult read) =>
        read.Outcome == DecisionOutcome.Answered ? read with { Picked = read.Comment, Comment = string.Empty } : read;
}
