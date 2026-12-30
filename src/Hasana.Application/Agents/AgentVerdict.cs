using Hasana.Domain.Reviews;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>A verdict as an agent reads it, with the round it answered and its words as Markdown.</summary>
public sealed record AgentVerdict(string Reviewer, int Round, Verdict Verdict, string Comment, DateTimeOffset At)
{
    /// <summary>Whether its reviewer gave another in its place, so that it counts no more.</summary>
    public bool IsReplaced { get; init; }

    /// <summary>What <paramref name="verdict" />, read with its round and reviewer, says in <paramref name="words" />.</summary>
    public static AgentVerdict From(ReviewVerdict verdict, string words) => new(verdict.Reviewer.NameAs(verdict.IsByAgent), verdict.Round.Number, verdict.Kind, words, verdict.At) { IsReplaced = verdict.IsReplaced };
}
