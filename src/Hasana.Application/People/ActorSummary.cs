using Hasana.Application.Rules;
using Hasana.Application.SignIn;
using Hasana.Domain.Activity;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Domain.Rules;

namespace Hasana.Application.People;

/// <summary>Who made something, as a list of what was done shows them.</summary>
/// <param name="Id">The id of the person, or of the person the agent acted for; null for an Actor that is no person and for a Former Asana user.</param>
/// <param name="Name">What the Actor is called; empty unless <see cref="IsNamed" />.</param>
public sealed record ActorSummary(long? Id, string Name, ActorKind Kind)
{
    /// <summary>Somebody who wrote in Asana and whom Asana did not name.</summary>
    public static readonly ActorSummary FORMER_ASANA_USER = new(null, string.Empty, ActorKind.Person) { IsNamed = false };

    /// <summary>Whether the Actor is told by name; false for a Rule the reader may not know, for someone outside and for a Former Asana user.</summary>
    public bool IsNamed { get; init; } = true;

    /// <summary>The path of the page of a Rule that still stands, when the reader may know it by name; null otherwise.</summary>
    public string? Path { get; init; }

    /// <summary>The Actor of <paramref name="kind" />, with <paramref name="person" /> the person behind it, null for an Actor that is no person.</summary>
    public static ActorSummary Of(Person? person, ActorKind kind) => new(person?.Id, kind.NameOf(person), kind) { IsNamed = kind is not (ActorKind.Rule or ActorKind.Outside) };

    /// <summary>The Actor of what the signed-in <paramref name="person" /> does.</summary>
    public static ActorSummary Of(SignedInPerson person) => new(person.Id, person.Name, ActorKind.Person);

    /// <summary>Who wrote <paramref name="comment" />, whose author is loaded; a Former Asana user for a person's comment without an author.</summary>
    public static ActorSummary OfAuthor(IWrittenComment comment) =>
        comment is { AuthorId: null, AuthorKind: ActorKind.Person } ? FORMER_ASANA_USER : Of(comment.Author, comment.AuthorKind);

    /// <summary>Who added <paramref name="comment" /> to a task, whose author and Rule are loaded, a Rule by name only when <paramref name="isRuleKnown" />.</summary>
    public static ActorSummary OfCommenter(Comment comment, bool isRuleKnown) =>
        comment.AuthorKind == ActorKind.Rule ? OfRule(isRuleKnown ? comment.Rule : null) : OfAuthor(comment);

    /// <summary>The Actor of <paramref name="entry" />, whose person and Rule are loaded, a Rule by name only when <paramref name="isRuleKnown" />.</summary>
    public static ActorSummary OfEntry(IActorEntry entry, bool isRuleKnown) =>
        entry.ActorKind == ActorKind.Rule ? OfRule(isRuleKnown ? entry.Rule : null) : Of(entry.Actor, entry.ActorKind);

    /// <summary>The Rule <paramref name="rule" />; without a name when it is null.</summary>
    public static ActorSummary OfRule(Rule? rule) =>
        rule is null
            ? Of(null, ActorKind.Rule)
            : new ActorSummary(null, rule.Name, ActorKind.Rule) { Path = rule.RemovedAt is null ? RuleLink.PathOf(rule.Holder, rule.Id) : null };
}
