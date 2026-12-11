using System.Linq.Expressions;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Visibility;

/// <summary>What one person may read.</summary>
public sealed class ReadScope
{
    /// <summary>The id of the person the scope belongs to.</summary>
    public long PersonId { get; }

    /// <summary>Whether the person works on the projects of at least one team.</summary>
    public bool CanWorkOnProjects { get; }

    /// <summary>The projects the person may read.</summary>
    public Expression<Func<Project, bool>> Projects { get; }

    /// <summary>The tasks the person may read.</summary>
    public Expression<Func<TaskItem, bool>> Tasks { get; }

    /// <summary>Creates the scope of <paramref name="personId" /> with <paramref name="reach" />.</summary>
    public ReadScope(long personId, ReadReach reach)
    {
        PersonId = personId;
        CanWorkOnProjects = reach.WorkedTeamIds.Count > 0;
        bool isAdmin = reach.IsWorkspaceAdmin;
        IReadOnlyCollection<long> workedTeamIds = reach.WorkedTeamIds;
        Projects = project => isAdmin
                              || project.Visibility == ProjectVisibility.Public
                              || workedTeamIds.Contains(project.TeamId)
                              || project.Members.Any(member => member.PersonId == personId);
        Tasks = ThroughProjects(Projects);
    }

    /// <summary>The tasks that live in a project satisfying <paramref name="projects" /> or are listed in one, and the subtasks of those tasks.</summary>
    private static Expression<Func<TaskItem, bool>> ThroughProjects(Expression<Func<Project, bool>> projects)
    {
        ParameterExpression task = Expression.Parameter(typeof(TaskItem), "task");
        ParameterExpression home = Expression.Parameter(typeof(TaskHome), "home");
        Expression<Func<TaskItem, IEnumerable<TaskHome>>> homesOf = item => item.Homes;
        Expression<Func<TaskItem, IEnumerable<TaskHome>>> parentHomesOf = item => item.Parent!.Homes;
        Expression ownProject = Expression.Invoke(projects, Expression.Property(task, nameof(TaskItem.Project)));
        Expression<Func<TaskHome, bool>> homeInProject = Expression.Lambda<Func<TaskHome, bool>>(
            Expression.Invoke(projects, Expression.Property(home, nameof(TaskHome.Project))), home);
        Expression<Func<IEnumerable<TaskHome>, Func<TaskHome, bool>, bool>> any = (homes, predicate) => homes.Any(predicate);
        Expression anyHome = Expression.Invoke(any, Expression.Invoke(homesOf, task), homeInProject);
        Expression hasParent = Expression.NotEqual(Expression.Property(task, nameof(TaskItem.Parent)), Expression.Constant(null, typeof(TaskItem)));
        Expression anyParentHome = Expression.AndAlso(hasParent, Expression.Invoke(any, Expression.Invoke(parentHomesOf, task), homeInProject));
        return Expression.Lambda<Func<TaskItem, bool>>(Expression.OrElse(ownProject, Expression.OrElse(anyHome, anyParentHome)), task);
    }
}
