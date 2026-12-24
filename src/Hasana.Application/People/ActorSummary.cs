using Hasana.Application.Projects;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Domain.Rules;

namespace Hasana.Application.People;

/// <summary>Who made something, as a list of what was done shows them.</summary>
/// <param name="Id">The id of the person, or of the person the agent acted for; null for an Actor that is no person.</param>
/// <param name="Name">What the Actor is called; empty unless <see cref="IsNamed" />.</param>
public sealed record ActorSummary(long? Id, string Name, ActorKind Kind)
{
    /// <summary>Whether the Actor is told by name; false for a Rule the reader may not know.</summary>
    public bool IsNamed { get; init; } = true;

    /// <summary>The path of the page of a Rule that still stands, when the reader may know it by name; null otherwise.</summary>
    public string? Path { get; init; }

    /// <summary>The Actor of <paramref name="kind" />, with <paramref name="person" /> the person behind it, null for an Actor that is no person.</summary>
    public static ActorSummary Of(Person? person, ActorKind kind) => new(person?.Id, kind.NameOf(person), kind) { IsNamed = kind != ActorKind.Rule };

    /// <summary>The Actor of <paramref name="entry" />, whose person and Rule are loaded, a Rule by name only when <paramref name="isRuleKnown" />.</summary>
    public static ActorSummary OfEntry(IActorEntry entry, bool isRuleKnown) =>
        entry.ActorKind == ActorKind.Rule ? OfRule(isRuleKnown ? entry.Rule : null) : Of(entry.Actor, entry.ActorKind);

    /// <summary>The Rule <paramref name="rule" />; without a name when it is null.</summary>
    private static ActorSummary OfRule(Rule? rule) =>
        rule is null
            ? Of(null, ActorKind.Rule)
            : new ActorSummary(null, rule.Name, ActorKind.Rule) { Path = rule.RemovedAt is null ? ProjectLink.RulePathOf(rule.ProjectId, rule.Id) : null };
}
