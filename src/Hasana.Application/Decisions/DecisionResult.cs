using Hasana.Domain.Reviews;

namespace Hasana.Application.Decisions;

/// <summary>What a decider answered in one round, their <paramref name="Words" /> as HTML, or as Markdown for an agent.</summary>
/// <param name="Picked">The name of the option picked; empty for any other outcome.</param>
/// <param name="Names">The Review type's own words for sending back and declining; null for Hasana's.</param>
public sealed record DecisionResult(DecisionOutcome Outcome, string Picked, string Words, DecisionNames? Names)
{
    /// <summary>The result of an answered <paramref name="round" />.</summary>
    public static DecisionResult From(DecisionRoundView round) =>
        new(round.Outcome!.Value, round.Options.FirstOrDefault(option => option.IsChosen)?.Name ?? string.Empty, round.AnswerHtml, round.Names);

    /// <summary>The result of an answered <paramref name="round" /> read with its chosen option and its request, whose answer the reader sees as <paramref name="words" />.</summary>
    public static DecisionResult From(DecisionRound round, string words) =>
        new(round.Outcome!.Value, round.Options.FirstOrDefault(option => option.IsChosen)?.Name ?? string.Empty, words, round.Request.Outcomes);
}
