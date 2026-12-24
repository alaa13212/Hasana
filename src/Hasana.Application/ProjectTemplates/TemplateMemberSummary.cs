using System.Linq.Expressions;
using Hasana.Domain.ProjectTemplates;

namespace Hasana.Application.ProjectTemplates;

/// <summary>A person a project template makes a Project member, who is left out of new projects while deactivated.</summary>
public sealed record TemplateMemberSummary(long PersonId, string Name, bool IsDeactivated)
{
    /// <summary>The summary of a template's member, as the database reads it.</summary>
    public static readonly Expression<Func<ProjectTemplateMember, TemplateMemberSummary>> FROM_MEMBER =
        member => new TemplateMemberSummary(member.PersonId, member.Person.Name, member.Person.DeactivatedAt != null);
}
