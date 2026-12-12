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

    /// <summary>The tasks the person may read because they may read a project that lists them.</summary>
    public Expression<Func<TaskItem, bool>> TasksThroughProjects { get; }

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
        TasksThroughProjects = ThroughProjects(Projects);
        Tasks = EitherOf(TasksThroughProjects, ThroughPeople(personId, reach.DispatchedTeamIds));
    }

    /// <summary>
    ///     The tasks the person asked for, is assigned, follows, or whose assignee team they lead or dispatch, and the
    ///     subtasks of those tasks.
    /// </summary>
    private static Expression<Func<TaskItem, bool>> ThroughPeople(long personId, IReadOnlyCollection<long> dispatchedTeamIds)
    {
        Expression<Func<TaskItem, bool>> own = task => task.RequesterId == personId
                                                       || task.AssigneeId == personId
                                                       || (task.AssigneeTeamId != null && dispatchedTeamIds.Contains(task.AssigneeTeamId.Value))
                                                       || task.Followers.Any(follower => follower.PersonId == personId);
        ParameterExpression subtask = Expression.Parameter(typeof(TaskItem), "subtask");
        Expression parent = Expression.Property(subtask, nameof(TaskItem.Parent));
        Expression throughParent = Expression.AndAlso(Expression.NotEqual(parent, Expression.Constant(null, typeof(TaskItem))), Expression.Invoke(own, parent));
        return EitherOf(own, Expression.Lambda<Func<TaskItem, bool>>(throughParent, subtask));
    }

    private static Expression<Func<TaskItem, bool>> EitherOf(Expression<Func<TaskItem, bool>> first, Expression<Func<TaskItem, bool>> second)
    {
        ParameterExpression task = Expression.Parameter(typeof(TaskItem), "task");
        return Expression.Lambda<Func<TaskItem, bool>>(Expression.OrElse(Expression.Invoke(first, task), Expression.Invoke(second, task)), task);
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
