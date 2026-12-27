using System.Linq.Expressions;
using Hasana.Application.People;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>A person added to a project.</summary>
public sealed record ProjectMemberSummary(long PersonId, string Name)
{
    /// <summary>The summary of a project member, as the database reads it.</summary>
    public static readonly Expression<Func<ProjectMember, ProjectMemberSummary>> FROM_MEMBER = member => new ProjectMemberSummary(member.PersonId, member.Person.Name);

    /// <summary><paramref name="person" /> as a member.</summary>
    public static ProjectMemberSummary From(PersonSummary person) => new(person.Id, person.Name);
}
