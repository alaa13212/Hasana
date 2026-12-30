using Hasana.Application.Agents;
using Hasana.Application.Extensions;
using Hasana.Application.Refusals;
using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>What became of one action in a run of a Rule, the one at <paramref name="Position" /> of those on the task's route, counting from 1.</summary>
/// <param name="Effect">What the action does; null on a task the reader may not read.</param>
/// <param name="SkippedFor">Why the action was skipped; null for one that was done and on a task the reader may not read.</param>
public sealed record RuleRunActionView(int Position, bool IsSkipped, RuleEffect? Effect, Refusal? SkippedFor)
{
    /// <summary>What there is to say about the action that was done; null for nothing and on a task the reader may not read.</summary>
    public RuleRunNote? Note { get; init; }

    /// <summary>The view of <paramref name="action" />, which <paramref name="shown" /> numbers, and only that unless it is told.</summary>
    public static RuleRunActionView From(RuleRunAction action, (int Position, bool IsTold) shown) =>
        new(shown.Position, action.SkippedFor is not null, shown.IsTold ? action.Effect : null, shown.IsTold && Enum.TryParse(action.SkippedFor, out Refusal reason) ? reason : null) { Note = shown.IsTold ? action.Note : null };

    /// <summary>This as an agent reads it, whose person knows what it names by <paramref name="names" />, with <paramref name="namedComments" /> for its comment.</summary>
    public RuleRunActionView ForAgent(IReadOnlyList<AgentRuleName> names, IReadOnlyDictionary<string, string> namedComments) => this with { Effect = Effect?.ForAgent(names, namedComments) };
}
