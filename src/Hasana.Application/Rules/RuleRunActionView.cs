using Hasana.Application.Agents;
using Hasana.Application.Extensions;
using Hasana.Application.Refusals;
using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>What became of one action in a run of a Rule: the one at <paramref name="Position" /> of the whole Rule as it was then, or, on a task the reader may not read, of the run, counting from 1.</summary>
/// <param name="Effect">What the action does; null on a task the reader may not read.</param>
/// <param name="SkippedFor">Why the action was skipped; null for one that was done and on a task the reader may not read.</param>
public sealed record RuleRunActionView(int Position, bool IsSkipped, RuleEffect? Effect, Refusal? SkippedFor)
{
    /// <summary>What there is to say about the action that was done; null for nothing and on a task the reader may not read.</summary>
    public RuleRunNote? Note { get; init; }

    /// <summary>The view of <paramref name="action" /> for who may read the task.</summary>
    public static RuleRunActionView From(RuleRunAction action) =>
        new(action.Position, action.SkippedFor is not null, action.Effect, Enum.TryParse(action.SkippedFor, out Refusal reason) ? reason : null) { Note = action.Note };

    /// <summary>The view of <paramref name="action" />, the one at <paramref name="place" /> of its run, for who may not read the task.</summary>
    public static RuleRunActionView Untold(RuleRunAction action, int place) => new(place, action.SkippedFor is not null, null, null);

    /// <summary>This as an agent reads it, whose person knows what it names by <paramref name="names" />, with <paramref name="namedComments" /> for its comment.</summary>
    public RuleRunActionView ForAgent(IReadOnlyList<AgentRuleName> names, IReadOnlyDictionary<string, string> namedComments) => this with { Effect = Effect?.ForAgent(names, namedComments) };
}
