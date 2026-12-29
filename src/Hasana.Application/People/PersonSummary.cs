using Hasana.Application.SignIn;
using System.Linq.Expressions;
using Hasana.Application.Teams;
using Hasana.Domain;
using Hasana.Domain.People;

namespace Hasana.Application.People;

/// <summary>A person in the workspace, as a list of people to pick from, or what they did, shows them.</summary>
public sealed record PersonSummary(long Id, string Name, string Email) : INamed
{
    /// <summary>The summary of a person, or null for none, as the database reads it.</summary>
    public static readonly Expression<Func<Person?, PersonSummary?>> FROM_PERSON_OR_NONE = person => person == null ? null : new PersonSummary(person.Id, person.Name, person.Email);

    private static readonly Func<Person?, PersonSummary?> SUMMARY_OF = FROM_PERSON_OR_NONE.Compile();

    /// <summary>The person signed in, whose email is left out.</summary>
    public static PersonSummary From(SignedInPerson person) => new(person.Id, person.Name, string.Empty);

    /// <summary>The summary of a person.</summary>
    public static PersonSummary From(Person person) => SUMMARY_OF(person)!;

    /// <summary>The summaries of <paramref name="people" /> in the order a person is picked from: by name.</summary>
    public static IReadOnlyList<PersonSummary> ByName(IEnumerable<Person> people) =>
        people.OrderBy(person => person.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(person => person.Id).Select(From).ToList();

    /// <summary>The summary of a team member, with no email.</summary>
    public static PersonSummary From(TeamMember member) => new(member.PersonId, member.Name, string.Empty);

    /// <summary>The summary of the person with <paramref name="id" />, known by name alone.</summary>
    public static PersonSummary Named(long id, string name) => new(id, name, string.Empty);

    /// <summary>The summary of a person as the author of what they, or their agent, did.</summary>
    public static PersonSummary Of(Person actor, bool isByAgent) => new(actor.Id, actor.NameAs(isByAgent), actor.Email);

    /// <summary>The person as the author of what their agent did.</summary>
    public PersonSummary AsAgent() => this with { Name = Person.NameByAgent(Name) };
}
