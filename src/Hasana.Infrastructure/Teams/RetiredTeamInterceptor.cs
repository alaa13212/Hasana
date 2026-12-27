using Hasana.Application.Refusals;
using Hasana.Domain.Goals;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Hasana.Infrastructure.Teams;

/// <summary>Refuses with <see cref="Refusal.TeamRetired" /> a save that gives a retired team work: a task, project, portfolio, goal, project template, review, decision or sub-team, new, moved to it or opened again.</summary>
internal sealed class RetiredTeamInterceptor : SaveChangesInterceptor
{
    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        HasanaDbContext db = (HasanaDbContext)eventData.Context!;
        HashSet<long> teamIds = [];
        HashSet<long> projectIds = [];
        foreach (EntityEntry entry in db.ChangeTracker.TrackedEntries().Where(entry => entry.State is EntityState.Added or EntityState.Modified).ToList())
        {
            if (TeamWork.Of(entry.Entity) is not { } work || (entry.State != EntityState.Added && !Array.Exists(work.GivenBy, property => entry.Property(property).IsModified)))
                continue;

            if (work.TeamId is { } teamId)
                teamIds.Add(teamId);
            else if (entry.Entity is TaskItem task)
                projectIds.Add(task.ProjectId);
        }

        projectIds.Remove(0);
        if (projectIds.Count > 0)
            teamIds.UnionWith(await db.Projects.IgnoreQueryFilters().Where(project => projectIds.Contains(project.Id)).Select(project => project.TeamId).ToListAsync(cancellationToken));

        await db.RequireTeamsInUseAsync(teamIds.Where(id => id != 0), cancellationToken);
        return result;
    }

    /// <summary>What a team works on: the id of the team, null for none and for a task of its project's team, and the properties whose change gives the team the work.</summary>
    private readonly record struct TeamWork(long? TeamId, params string[] GivenBy)
    {
        /// <summary>The work <paramref name="entity" /> is, which its team is given when it is added too; null when it is none.</summary>
        public static TeamWork? Of(object entity) => entity switch
        {
            TaskItem { IsClosed: false } task => new TeamWork(task.AssigneeTeamId, nameof(TaskItem.AssigneeTeamId), nameof(TaskItem.ProjectId), nameof(TaskItem.ClosedAt), nameof(TaskItem.DeletedAt)),
            TaskItem closed => new TeamWork(closed.AssigneeTeamId),
            Deliverable deliverable => new TeamWork(deliverable.TeamId),
            Project { IsCompleted: false, IsArchived: false } project => new TeamWork(project.TeamId, nameof(Project.TeamId), nameof(Project.CompletedAt), nameof(Project.IsArchived)),
            Project over => new TeamWork(over.TeamId, nameof(Project.TeamId)),
            Portfolio portfolio => new TeamWork(portfolio.TeamId, nameof(Portfolio.TeamId)),
            Goal { IsClosed: false } goal => new TeamWork(goal.TeamId, nameof(Goal.TeamId), nameof(Goal.ClosingUpdateId), nameof(Goal.DeletedAt)),
            Goal closed => new TeamWork(closed.TeamId, nameof(Goal.TeamId)),
            ProjectTemplate template => new TeamWork(template.TeamId, nameof(ProjectTemplate.TeamId)),
            DecisionRound round => new TeamWork(round.TeamId, nameof(DecisionRound.TeamId)),
            Team team => new TeamWork(team.ParentId, nameof(Team.ParentId)),
            _ => null,
        };
    }
}
