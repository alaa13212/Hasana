using Hasana.Domain.People;

namespace Hasana.Application.People;

/// <summary>A person in the workspace, as a list of people to pick from, or what they did, shows them.</summary>
public sealed record PersonSummary(long Id, string Name, string Email)
{
    /// <summary>The summary of a person.</summary>
    public static PersonSummary From(Person person) => new(person.Id, person.Name, person.Email);

    /// <summary>The summary of a person as the author of what they, or their agent, did.</summary>
    public static PersonSummary Of(Person actor, bool isByAgent) => new(actor.Id, actor.NameAs(isByAgent), actor.Email);
}
