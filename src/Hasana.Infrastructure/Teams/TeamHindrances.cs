using Hasana.Application.Goals;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Teams;
using Hasana.Application.Visibility;
using Hasana.Domain;
using Hasana.Domain.Goals;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Teams;

internal sealed class TeamHindrances(HasanaDbContext db, IVisibility visibility) : ITeamHindrances
{
    public async Task<IReadOnlyList<TeamHindrance>> FindAsync(long teamId, TeamRemoval removal, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        TeamHindrance[] all = removal == TeamRemoval.Delete ? await FindAnythingAsync(teamId, scope, cancellationToken) : await FindOpenAsync(teamId, scope, cancellationToken);
        return all.Where(hindrance => hindrance.Count > 0).ToList();
    }

    /// <summary>Everything the team with <paramref name="teamId" /> has or was asked for.</summary>
    private async Task<TeamHindrance[]> FindAnythingAsync(long teamId, ReadScope scope, CancellationToken cancellationToken)
    {
        IQueryable<Project> projects = db.Projects.IgnoreQueryFilters().Where(project => project.TeamId == teamId);
        IQueryable<Goal> goals = db.Goals.IgnoreQueryFilters().Where(goal => goal.TeamId == teamId);
        IQueryable<ProjectTemplate> templates = db.ProjectTemplates.IgnoreQueryFilters().Where(template => template.TeamId == teamId);
        IQueryable<TaskItem> tasks = db.Tasks.IgnoreQueryFilters();
        IQueryable<TaskItem> reviewed = tasks.Where(task => db.Deliverables.IgnoreQueryFilters().Any(deliverable => deliverable.Review.TaskId == task.Id
                                                                                                                  && (deliverable.TeamId == teamId || deliverable.Reviewers.Any(reviewer => reviewer.TeamId == teamId)))
                                                            || db.RoundAsks.IgnoreQueryFilters().Any(ask => ask.TaskId == task.Id && ask.TeamId == teamId && ask.DecisionRoundId == null)
                                                            || db.ExpectedDeliverables.IgnoreQueryFilters().Any(expected => expected.TaskId == task.Id && expected.ApproverTeamId == teamId));
        IQueryable<TaskItem> decided = tasks.Where(task => db.DecisionRounds.IgnoreQueryFilters().Any(round => round.Request.TaskId == task.Id && round.TeamId == teamId)
                                                           || db.RoundAsks.IgnoreQueryFilters().Any(ask => ask.TaskId == task.Id && ask.TeamId == teamId && ask.DecisionRoundId != null));
        IQueryable<TaskItem> deleted = tasks.Where(task => task.DeletedAt != null && (task.AssigneeTeamId == teamId || reviewed.Any(other => other.Id == task.Id) || decided.Any(other => other.Id == task.Id)));
        return
        [
            await CountAsync(TeamHindranceKind.SubTeams, db.Teams.Where(team => team.ParentId == teamId), cancellationToken),
            await CountAsync(TeamHindranceKind.Projects, new Sought<Project>(projects.Where(project => project.DeletedAt == null), scope.Projects, ProjectLink.PathOf), cancellationToken),
            await CountAsync(TeamHindranceKind.Portfolios, new Sought<Portfolio>(db.Portfolios.Where(portfolio => portfolio.TeamId == teamId), scope.Portfolios, PortfolioLink.PathOf), cancellationToken),
            await CountAsync(TeamHindranceKind.Goals, new Sought<Goal>(goals.Where(goal => goal.DeletedAt == null), scope.Goals, GoalLink.PathOf), cancellationToken),
            await CountAsync(TeamHindranceKind.ProjectTemplates, new Sought<ProjectTemplate>(templates.Where(template => template.DeletedAt == null), scope.ProjectTemplates, ProjectTemplateLink.PathOf), cancellationToken),
            await CountTasksAsync(TeamHindranceKind.Tasks, new SoughtTasks(db.Tasks.Where(task => task.AssigneeTeamId == teamId), scope), cancellationToken),
            await CountTasksAsync(TeamHindranceKind.Reviews, new SoughtTasks(reviewed.Where(task => task.DeletedAt == null), scope), cancellationToken),
            await CountTasksAsync(TeamHindranceKind.Decisions, new SoughtTasks(decided.Where(task => task.DeletedAt == null), scope), cancellationToken),
            await CountAsync(TeamHindranceKind.DeletedProjects, new Sought<Project>(projects.Where(project => project.DeletedAt != null), scope.Projects), cancellationToken),
            await CountAsync(TeamHindranceKind.DeletedGoals, new Sought<Goal>(goals.Where(goal => goal.DeletedAt != null), scope.Goals), cancellationToken),
            await CountAsync(TeamHindranceKind.DeletedProjectTemplates, new Sought<ProjectTemplate>(templates.Where(template => template.DeletedAt != null), scope.ProjectTemplates), cancellationToken),
            TeamHindrance.Of(TeamHindranceKind.DeletedTasks, (await deleted.CountAsync(cancellationToken),
                await deleted.Where(scope.Tasks).OrderBy(task => task.Name).ThenBy(task => task.Id).Take(TeamHindrance.MAX_NAMED).Select(TeamHindranceItem.FROM_DELETED_TASK).ToListAsync(cancellationToken))),
        ];
    }

    /// <summary>What the team with <paramref name="teamId" /> still works on.</summary>
    private async Task<TeamHindrance[]> FindOpenAsync(long teamId, ReadScope scope, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> open = db.Tasks.Where(task => task.ClosedAt == null);
        IQueryable<AskedTeam> toReview = db.TeamsAskedToReview();
        IQueryable<AskedTeam> toDecide = db.TeamsAskedToDecide();
        return
        [
            await CountAsync(TeamHindranceKind.TeamsInUse, db.Teams.InUse().Where(team => team.ParentId == teamId), cancellationToken),
            await CountAsync(TeamHindranceKind.ActiveProjects, new Sought<Project>(db.Projects.Where(Project.IS_IN_WORK).Where(project => project.TeamId == teamId), scope.Projects, ProjectLink.PathOf), cancellationToken),
            await CountAsync(TeamHindranceKind.OpenGoals, new Sought<Goal>(db.Goals.Where(goal => goal.TeamId == teamId && goal.ClosingUpdateId == null), scope.Goals, GoalLink.PathOf), cancellationToken),
            await CountTasksAsync(TeamHindranceKind.OpenTasks, new SoughtTasks(open.Where(task => (task.AssigneeTeamId ?? task.Project.TeamId) == teamId), scope), cancellationToken),
            await CountTasksAsync(TeamHindranceKind.OpenReviews, new SoughtTasks(open.Where(task => toReview.Any(ask => ask.TaskId == task.Id && ask.TeamId == teamId)), scope), cancellationToken),
            await CountTasksAsync(TeamHindranceKind.OpenDecisions, new SoughtTasks(open.Where(task => toDecide.Any(ask => ask.TaskId == task.Id && ask.TeamId == teamId)), scope), cancellationToken),
        ];
    }

    private Task<TeamHindrance> CountAsync(TeamHindranceKind kind, IQueryable<Team> teams, CancellationToken cancellationToken) =>
        CountAsync(kind, new Sought<Team>(teams, _ => true, TeamLink.PathOf), cancellationToken);

    private static async Task<TeamHindrance> CountAsync<T>(TeamHindranceKind kind, Sought<T> sought, CancellationToken cancellationToken) where T : class, INamed
    {
        int count = await sought.Items.CountAsync(cancellationToken);
        if (count == 0)
            return TeamHindrance.None(kind);

        List<T> named = await sought.Items.Where(sought.Readable).OrderBy(item => item.Name).Take(TeamHindrance.MAX_NAMED).AsNoTracking().ToListAsync(cancellationToken);
        return TeamHindrance.Of(kind, (count, named.Select(item => TeamHindranceItem.From(item, sought.PathOf?.Invoke(item.Id)))));
    }

    private async Task<TeamHindrance> CountTasksAsync(TeamHindranceKind kind, SoughtTasks sought, CancellationToken cancellationToken)
    {
        (IQueryable<TaskItem> tasks, ReadScope scope) = sought;
        int count = await tasks.CountAsync(cancellationToken);
        long[] namedIds = count == 0 ? [] : await tasks.Where(scope.Tasks).OrderBy(task => task.Name).ThenBy(task => task.Id).Take(TeamHindrance.MAX_NAMED).Select(task => task.Id).ToArrayAsync(cancellationToken);
        List<TaskPage> pages = await db.ReadTaskPagesAsync(scope, namedIds, cancellationToken);
        return TeamHindrance.Of(kind, (count, pages.OrderBy(page => page.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(page => TeamHindranceItem.From(page, page.PageProjectId is { } projectId ? ProjectLink.TaskPathOf(projectId, page.Id) : null))));
    }
}
