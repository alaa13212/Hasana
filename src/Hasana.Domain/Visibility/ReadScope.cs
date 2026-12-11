using System.Linq.Expressions;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Visibility;

/// <summary>What one person may read: the one definition every project and task query shares.</summary>
public sealed class ReadScope
{
    /// <summary>The id of the person the scope belongs to.</summary>
    public long PersonId { get; }

    /// <summary>The projects the person may read.</summary>
    public Expression<Func<Project, bool>> Projects { get; }

    /// <summary>The tasks the person may read, through the project they sit in.</summary>
    public Expression<Func<TaskItem, bool>> Tasks { get; }

    /// <summary>Creates the scope of <paramref name="personId" /> with <paramref name="reach" />.</summary>
    public ReadScope(long personId, ReadReach reach)
    {
        PersonId = personId;
        bool isAdmin = reach.IsWorkspaceAdmin;
        IReadOnlyCollection<long> workedTeamIds = reach.WorkedTeamIds;
        Projects = project => isAdmin
                              || project.Visibility == ProjectVisibility.Public
                              || workedTeamIds.Contains(project.TeamId)
                              || project.Members.Any(member => member.PersonId == personId);
        Tasks = task => !Equals(task.Project, null)
                        && (isAdmin
                            || task.Project.Visibility == ProjectVisibility.Public
                            || workedTeamIds.Contains(task.Project.TeamId)
                            || task.Project.Members.Any(member => member.PersonId == personId));
    }
}
