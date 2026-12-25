using Hasana.Domain.People;

namespace Hasana.Domain.Extensions;

/// <summary>What an Actor of each kind is called.</summary>
public static class ActorKindExtensions
{
    private const string GITHUB_NAME = "GitHub";
    private const string HASANA_NAME = "Hasana";

    /// <summary>Whether the Actor is a person or a person's agent.</summary>
    public static bool HasPerson(this ActorKind kind) => kind is ActorKind.Person or ActorKind.Agent;

    /// <summary>The Actor's name on what it did, with <paramref name="person" /> the person behind it, null for an Actor that is no person; empty for a Rule and for someone outside, whom each language names in its own words.</summary>
    public static string NameOf(this ActorKind kind, Person? person) => kind switch
    {
        ActorKind.Person => person!.NameAs(isByAgent: false),
        ActorKind.Agent => person!.NameAs(isByAgent: true),
        ActorKind.GitHub => GITHUB_NAME,
        ActorKind.Hasana => HASANA_NAME,
        ActorKind.Rule or ActorKind.Outside => string.Empty,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
