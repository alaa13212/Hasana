using System.Linq.Expressions;
using Hasana.Domain.People;

namespace Hasana.Application.People;

/// <summary>A person as a workspace admin's list of people shows them.</summary>
public sealed record ListedPerson(long Id, string Name, string Email, bool IsWorkspaceAdmin, bool IsDeactivated)
{
    /// <summary>A person, as the database reads them.</summary>
    public static readonly Expression<Func<Person, ListedPerson>> FROM_PERSON = person =>
        new ListedPerson(person.Id, person.Name, person.Email, person.IsWorkspaceAdmin, person.DeactivatedAt != null);
}
