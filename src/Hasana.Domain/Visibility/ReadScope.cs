using Hasana.Domain.Forms;
using System.Linq.Expressions;
using Hasana.Domain.Extensions;
using Hasana.Domain.Goals;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Visibility;

/// <summary>What one person, or an Actor that is no person, may read.</summary>
public sealed class ReadScope
{
    /// <summary>The id the scope of an Actor that is no person carries, which no person has.</summary>
    public const long NOBODY_ID = 0;

    /// <summary>What everybody in the workspace may read, whatever their teams.</summary>
    public static readonly ReadScope ANYBODY = new(NOBODY_ID, new ReadReach(false, false, [], []));

    private readonly ReadReach _reach;
    private Expression<Func<Project, bool>>? _projects;
    private Expression<Func<RuleGoneProject, bool>>? _goneProjects;
    private Expression<Func<Portfolio, bool>>? _portfolios;
    private Expression<Func<Goal, bool>>? _goals;
    private Expression<Func<ProjectTemplate, bool>>? _projectTemplates;
    private Expression<Func<Form, bool>>? _dispatchedForms;
    private Expression<Func<TaskItem, bool>>? _tasksThroughProjects;
    private Expression<Func<TaskItem, bool>>? _tasksAtHand;
    private Expression<Func<TaskItem, bool>>? _heldTasks;
    private Expression<Func<TaskItem, bool>>? _followedBelow;
    private Expression<Func<TaskItem, bool>>? _ownAccess;
    private Expression<Func<TaskItem, bool>>? _tasks;
    private Expression<Func<TaskItem, bool>>? _tasksOnlyFromBelow;

    /// <summary>The id of the person the scope belongs to; <see cref="NOBODY_ID" /> for an Actor that is no person.</summary>
    public long PersonId { get; }

    /// <summary>Whether an agent of the person reads.</summary>
    public bool IsAgent { get; init; }

    /// <summary>Whether the person works on the projects of at least one team.</summary>
    public bool CanWorkOnProjects { get; }

    /// <summary>The projects the person may read.</summary>
    public Expression<Func<Project, bool>> Projects => _projects ??= BuildProjects();

    /// <summary>The purged projects the person could read.</summary>
    public Expression<Func<RuleGoneProject, bool>> GoneProjects => _goneProjects ??= BuildGoneProjects();

    /// <summary>The portfolios the person may read.</summary>
    public Expression<Func<Portfolio, bool>> Portfolios => _portfolios ??= BuildPortfolios();

    /// <summary>The goals the person may read, among them the ones they own.</summary>
    public Expression<Func<Goal, bool>> Goals => _goals ??= BuildGoals();

    /// <summary>The project templates the person may read and use: the Public ones and those of the teams whose projects they work on, for a workspace admin too.</summary>
    public Expression<Func<ProjectTemplate, bool>> ProjectTemplates => _projectTemplates ??= BuildProjectTemplates();

    /// <summary>The Forms of the projects of teams the person leads or dispatches, whose introduction they may read even while nobody may send the Form.</summary>
    public Expression<Func<Form, bool>> DispatchedForms => _dispatchedForms ??= BuildDispatchedForms();

    /// <summary>The tasks the person may read, among them the tasks above a task they follow and the subtasks of one.</summary>
    public Expression<Func<TaskItem, bool>> Tasks => _tasks ??= OwnAccess().Or(FollowedBelow());

    /// <summary>Those of <see cref="Tasks" /> that the person may read as the task's Requester or assignee, or because they may read the project that owns it.</summary>
    public Expression<Func<TaskItem, bool>> TasksAtHand => _tasksAtHand ??= BuildTasksAtHand();

    /// <summary>The tasks the person may read because they may read a project that lists them.</summary>
    public Expression<Func<TaskItem, bool>> TasksThroughProjects => _tasksThroughProjects ??= ThroughProjects(Projects);

    /// <summary>The tasks the person may read only because they follow a task below them, which they may not make themselves a Follower of.</summary>
    public Expression<Func<TaskItem, bool>> TasksOnlyFromBelow => _tasksOnlyFromBelow ??= FollowedBelow().And(OwnAccess().Not());

    /// <summary>The tasks in the person's hands: assigned to them or to a team they lead or dispatch, or given to them by <see cref="ReadReach.HeldTaskIds" />, and the subtasks of those tasks.</summary>
    public Expression<Func<TaskItem, bool>> HeldTasks => _heldTasks ??= BuildHeldTasks();

    /// <summary>Creates the scope of <paramref name="personId" /> with <paramref name="reach" />.</summary>
    public ReadScope(long personId, ReadReach reach)
    {
        PersonId = personId;
        _reach = reach;
        CanWorkOnProjects = reach.WorkedTeamIds.Count > 0;
    }

    private Expression<Func<Project, bool>> BuildProjects()
    {
        long personId = PersonId;
        bool isAdmin = _reach.IsWorkspaceAdmin;
        IReadOnlyCollection<long> workedTeamIds = _reach.WorkedTeamIds;
        return new ReaderConditions<Project>(_ => isAdmin, project => project.Visibility == ItemVisibility.Public,
            project => workedTeamIds.Contains(project.TeamId), project => project.Members.Any(member => member.PersonId == personId)).MayRead;
    }

    private Expression<Func<RuleGoneProject, bool>> BuildGoneProjects()
    {
        long personId = PersonId;
        bool isAdmin = _reach.IsWorkspaceAdmin;
        IReadOnlyCollection<long> workedTeamIds = _reach.WorkedTeamIds;
        return new ReaderConditions<RuleGoneProject>(_ => isAdmin, project => project.Visibility == ItemVisibility.Public,
            project => workedTeamIds.Contains(project.TeamId), project => project.MemberIds.Contains(personId)).MayRead;
    }

    private Expression<Func<Portfolio, bool>> BuildPortfolios()
    {
        long personId = PersonId;
        bool isAdmin = _reach.IsWorkspaceAdmin;
        IReadOnlyCollection<long> workedTeamIds = _reach.WorkedTeamIds;
        return new ReaderConditions<Portfolio>(_ => isAdmin, portfolio => portfolio.Visibility == ItemVisibility.Public,
            portfolio => workedTeamIds.Contains(portfolio.TeamId), portfolio => portfolio.Members.Any(member => member.PersonId == personId)).MayRead;
    }

    private Expression<Func<Goal, bool>> BuildGoals()
    {
        long personId = PersonId;
        bool isAdmin = _reach.IsWorkspaceAdmin;
        bool isTopLead = _reach.IsTopLead;
        IReadOnlyCollection<long> workedTeamIds = _reach.WorkedTeamIds;
        return new ReaderConditions<Goal>(_ => isAdmin, goal => goal.Visibility == ItemVisibility.Public,
            goal => goal.TeamId == null ? isTopLead : workedTeamIds.Contains(goal.TeamId.Value),
            goal => goal.OwnerId == personId || goal.Members.Any(member => member.PersonId == personId)).MayRead;
    }

    private Expression<Func<ProjectTemplate, bool>> BuildProjectTemplates()
    {
        IReadOnlyCollection<long> workedTeamIds = _reach.WorkedTeamIds;
        return template => template.Visibility == ItemVisibility.Public || workedTeamIds.Contains(template.TeamId);
    }

    private Expression<Func<Form, bool>> BuildDispatchedForms()
    {
        IReadOnlyCollection<long> dispatchedTeamIds = _reach.DispatchedTeamIds;
        return form => dispatchedTeamIds.Contains(form.Project.TeamId);
    }

    private Expression<Func<TaskItem, bool>> BuildTasksAtHand()
    {
        long personId = PersonId;
        return InProjects(Projects).Or(task => task.RequesterId == personId || task.AssigneeId == personId);
    }

    private Expression<Func<TaskItem, bool>> BuildHeldTasks()
    {
        long personId = PersonId;
        IReadOnlyCollection<long> dispatchedTeamIds = _reach.DispatchedTeamIds;
        IReadOnlyCollection<long> heldTaskIds = _reach.HeldTaskIds;
        return WithSubtasks(task => task.AssigneeId == personId || heldTaskIds.Contains(task.Id)
                                    || (task.AssigneeTeamId != null && dispatchedTeamIds.Contains(task.AssigneeTeamId.Value)));
    }

    private Expression<Func<TaskItem, bool>> FollowedBelow()
    {
        if (_followedBelow is { } cached)
            return cached;

        long personId = PersonId;
        return _followedBelow = task => task.Descendants.Any(below => below.Task.Followers.Any(follower => follower.PersonId == personId));
    }

    private Expression<Func<TaskItem, bool>> OwnAccess()
    {
        if (_ownAccess is { } cached)
            return cached;

        long personId = PersonId;
        IReadOnlyCollection<long> dispatchedTeamIds = _reach.DispatchedTeamIds;
        Expression<Func<TaskItem, bool>> awaited = WithSubtasks(task => task.RequesterId == personId
                                                                        || task.Followers.Any(follower => follower.PersonId == personId)
                                                                        || (task.Review != null
                                                                            && task.Review.Deliverables.Any(deliverable =>
                                                                                (deliverable.Reviewers.Any(reviewer => reviewer.PersonId == personId)
                                                                                 || (deliverable.TeamId != null && dispatchedTeamIds.Contains(deliverable.TeamId.Value)))
                                                                                && !deliverable.Rounds.Any(round => round.EndedAt != null && round.Number == deliverable.Rounds.Count)))
                                                                        || task.DecisionRequests.Any(decision => decision.Rounds.Any(round =>
                                                                            (round.DeciderId == personId || (round.TeamId != null && dispatchedTeamIds.Contains(round.TeamId.Value)))
                                                                            && round.EndedAt == null && round.Number == decision.Rounds.Count)));
        return _ownAccess = TasksThroughProjects.Or(HeldTasks.Or(awaited));
    }

    /// <summary>The tasks satisfying <paramref name="tasks" /> and their subtasks at any depth.</summary>
    private static Expression<Func<TaskItem, bool>> WithSubtasks(Expression<Func<TaskItem, bool>> tasks)
    {
        ParameterExpression task = Expression.Parameter(typeof(TaskItem), "task");
        ParameterExpression above = Expression.Parameter(typeof(TaskAncestor), "above");
        Expression<Func<TaskItem, IEnumerable<TaskAncestor>>> ancestorsOf = item => item.Ancestors;
        Expression<Func<TaskAncestor, bool>> isSatisfied = Expression.Lambda<Func<TaskAncestor, bool>>(
            Expression.Invoke(tasks, Expression.Property(above, nameof(TaskAncestor.Ancestor))), above);
        Expression<Func<IEnumerable<TaskAncestor>, Func<TaskAncestor, bool>, bool>> any = (ancestors, predicate) => ancestors.Any(predicate);
        Expression throughAncestor = Expression.Invoke(any, Expression.Invoke(ancestorsOf, task), isSatisfied);
        return Expression.Lambda<Func<TaskItem, bool>>(Expression.OrElse(Expression.Invoke(tasks, task), throughAncestor), task);
    }

    /// <summary>The tasks that a project satisfying <paramref name="projects" /> owns.</summary>
    private static Expression<Func<TaskItem, bool>> InProjects(Expression<Func<Project, bool>> projects)
    {
        Expression<Func<TaskItem, Project>> projectOf = item => item.Project;
        return Expression.Lambda<Func<TaskItem, bool>>(Expression.Invoke(projects, projectOf.Body), projectOf.Parameters);
    }

    /// <summary>The tasks that a project satisfying <paramref name="projects" /> owns or lists, and the subtasks of those tasks.</summary>
    private static Expression<Func<TaskItem, bool>> ThroughProjects(Expression<Func<Project, bool>> projects)
    {
        Expression<Func<TaskItem, Func<Project, bool>, bool>> throughProjects = (item, isSatisfied) =>
            isSatisfied(item.Project)
            || item.Homes.Any(home => home.ProjectId != item.ProjectId && isSatisfied(home.Project))
            || item.Ancestors.Any(above =>
                (above.Ancestor.ProjectId != item.ProjectId && isSatisfied(above.Ancestor.Project))
                || above.Ancestor.Homes.Any(home => home.ProjectId != above.Ancestor.ProjectId && isSatisfied(home.Project)));
        ParameterExpression task = Expression.Parameter(typeof(TaskItem), "task");
        return Expression.Lambda<Func<TaskItem, bool>>(Expression.Invoke(throughProjects, task, projects), task);
    }
}
