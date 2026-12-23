using Hasana.Domain.Extensions;
using Hasana.Domain.People;

namespace Hasana.Application.People;

/// <summary>Who made something, as a list of what was done shows them.</summary>
/// <param name="Id">The id of the person, or of the person the agent acted for; null for an Actor that is no person.</param>
public sealed record ActorSummary(long? Id, string Name, ActorKind Kind)
{
    /// <summary>The Actor of <paramref name="kind" />, with <paramref name="person" /> the person behind it, null for an Actor that is no person.</summary>
    public static ActorSummary Of(Person? person, ActorKind kind) => new(person?.Id, kind.NameOf(person), kind);

    /// <summary>The person as an Actor by themselves.</summary>
    public static implicit operator ActorSummary(PersonSummary person) => new(person.Id, person.Name, ActorKind.Person);
}
