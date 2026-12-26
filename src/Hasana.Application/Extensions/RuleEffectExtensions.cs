using Hasana.Application.Agents;
using Hasana.Domain.Rules;

namespace Hasana.Application.Extensions;

internal static class RuleEffectExtensions
{
    /// <summary>The effect with what <paramref name="namedComments" /> shows for its comment, and without the value of a Custom field that <paramref name="names" /> has no name for.</summary>
    public static RuleEffect ForAgent(this RuleEffect effect, IReadOnlyList<AgentRuleName> names, IReadOnlyDictionary<string, string> namedComments) => effect with
    {
        Comment = effect.Comment is { } comment ? namedComments[comment] : null,
        Value = names.Any(name => name is { Thing: RuleThing.Field, Name: null } && name.Id == effect.FieldId) ? null : effect.Value,
    };
}
