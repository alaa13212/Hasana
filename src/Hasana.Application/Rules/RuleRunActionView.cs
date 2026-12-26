using Hasana.Application.Refusals;
using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>What became of one action in a run of a Rule.</summary>
/// <param name="Effect">What the action does; null on a task the reader may not read.</param>
/// <param name="SkippedFor">Why the action was skipped; null for one that was done and on a task the reader may not read.</param>
public sealed record RuleRunActionView(int Position, bool IsSkipped, RuleEffect? Effect, Refusal? SkippedFor)
{
    /// <summary>The view of <paramref name="action" />, only numbered unless <paramref name="isTold" />.</summary>
    public static RuleRunActionView From(RuleRunAction action, bool isTold) =>
        new(action.Position, action.SkippedFor is not null, isTold ? action.Effect : null, isTold && Enum.TryParse(action.SkippedFor, out Refusal reason) ? reason : null);

    /// <summary>This, with what <paramref name="named" /> shows for its stored comment, if it has one.</summary>
    public RuleRunActionView WithComments(IReadOnlyDictionary<string, string> named) => Effect is { Comment: { } comment } effect ? this with { Effect = effect with { Comment = named[comment] } } : this;
}
