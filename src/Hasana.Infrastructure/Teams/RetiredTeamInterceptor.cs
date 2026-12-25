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
        List<EntityEntry> entries = db.ChangeTracker.Entries().Where(entry => entry.State is EntityState.Added or EntityState.Modified).ToList();
        HashSet<long> given = entries.Select(TeamGivenWorkBy).OfType<long>().ToHashSet();
        List<TaskItem> ofProjects = entries.Where(entry => entry.Entity is TaskItem { AssigneeTeamId: null } && IsWorkGiven(entry)).Select(entry => (TaskItem)entry.Entity).ToList();
        if (ofProjects.Count > 0)
        {
            long[] projectIds = ofProjects.Select(task => task.ProjectId).Where(id => id != 0).Distinct().ToArray();
            given.UnionWith(await db.Projects.IgnoreQueryFilters().Where(project => projectIds.Contains(project.Id)).Select(project => project.TeamId).ToListAsync(cancellationToken));
        }

        await db.RequireTeamsInUseAsync(given.Where(id => id != 0), cancellationToken);
        return result;
    }

    /// <summary>The id of the team <paramref name="entry" /> gives work to; null for none, and for a task of its project's team.</summary>
    private static long? TeamGivenWorkBy(EntityEntry entry) => IsWorkGiven(entry)
        ? entry.Entity switch
        {
            TaskItem task => task.AssigneeTeamId,
            Project project => project.TeamId,
            Portfolio portfolio => portfolio.TeamId,
            Goal goal => goal.TeamId,
            ProjectTemplate template => template.TeamId,
            Deliverable deliverable => deliverable.TeamId,
            DecisionRound round => round.TeamId,
            Team team => team.ParentId,
            _ => null,
        }
        : null;

    /// <summary>Whether <paramref name="entry" /> adds, moves or opens again something a team works on.</summary>
    private static bool IsWorkGiven(EntityEntry entry) => entry.Entity switch
    {
        TaskItem { IsClosed: false } => entry.State == EntityState.Added || HasChanged(entry, nameof(TaskItem.AssigneeTeamId), nameof(TaskItem.ProjectId), nameof(TaskItem.ClosedAt), nameof(TaskItem.DeletedAt)),
        TaskItem or Deliverable => entry.State == EntityState.Added,
        Project { IsCompleted: false, IsArchived: false } => entry.State == EntityState.Added || HasChanged(entry, nameof(Project.TeamId), nameof(Project.CompletedAt), nameof(Project.IsArchived)),
        Project => entry.State == EntityState.Added || HasChanged(entry, nameof(Project.TeamId)),
        Portfolio => entry.State == EntityState.Added || HasChanged(entry, nameof(Portfolio.TeamId)),
        Goal { IsClosed: false } => entry.State == EntityState.Added || HasChanged(entry, nameof(Goal.TeamId), nameof(Goal.ClosingUpdateId), nameof(Goal.DeletedAt)),
        Goal => entry.State == EntityState.Added || HasChanged(entry, nameof(Goal.TeamId)),
        ProjectTemplate => entry.State == EntityState.Added || HasChanged(entry, nameof(ProjectTemplate.TeamId)),
        DecisionRound => entry.State == EntityState.Added || HasChanged(entry, nameof(DecisionRound.TeamId)),
        Team => entry.State == EntityState.Added || HasChanged(entry, nameof(Team.ParentId)),
        _ => false,
    };

    private static bool HasChanged(EntityEntry entry, params ReadOnlySpan<string> properties)
    {
        foreach (string property in properties)
        {
            if (entry.Property(property).IsModified)
                return true;
        }

        return false;
    }
}
