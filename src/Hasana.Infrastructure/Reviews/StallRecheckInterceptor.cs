using Hasana.Application.Jobs;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Queues, with any save that gives a team another lead or place in the tree, or a task or project another team, a look at the stalled reviews and decisions whose move that may give to other leads.</summary>
internal sealed class StallRecheckInterceptor : SaveChangesInterceptor
{
    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        HasanaDbContext db = (HasanaDbContext)eventData.Context!;
        long[] teamIds = db.ChangeTracker.TrackedEntries<TeamMembership>().Where(IsLeadChange).Select(entry => entry.Entity.TeamId)
            .Concat(db.ChangeTracker.TrackedEntries<Team>().Where(entry => IsChanged(entry, nameof(Team.ParentId))).Select(entry => entry.Entity.Id))
            .Concat(db.ChangeTracker.TrackedEntries<Project>().Where(entry => IsChanged(entry, nameof(Project.TeamId))).Select(entry => entry.Entity.TeamId))
            .Where(teamId => teamId > 0)
            .Distinct()
            .ToArray();
        long[] movedIds = db.ChangeTracker.TrackedEntries<TaskItem>()
            .Where(entry => IsChanged(entry, nameof(TaskItem.AssigneeTeamId)) || IsChanged(entry, nameof(TaskItem.ProjectId)))
            .Select(entry => entry.Entity.Id)
            .ToArray();
        long[] taskIds = movedIds.Length == 0 ? [] : await db.Tasks.PossiblyLeftToLeads().Where(task => movedIds.Contains(task.Id)).Select(task => task.Id).ToArrayAsync(cancellationToken);
        if (teamIds.Length > 0 || taskIds.Length > 0)
            eventData.Scoped<IJobQueue>().EnqueueOnSave(new RecheckReviews { TeamIds = teamIds, TaskIds = taskIds });

        return result;
    }

    /// <summary>Whether the save gives or takes a lead's seat.</summary>
    private static bool IsLeadChange(EntityEntry<TeamMembership> entry) => entry.State switch
    {
        EntityState.Added or EntityState.Deleted => entry.Entity.Role == TeamRole.Lead,
        EntityState.Modified => entry.Entity.Role != entry.Property(seat => seat.Role).OriginalValue && (entry.Entity.Role == TeamRole.Lead || entry.Property(seat => seat.Role).OriginalValue == TeamRole.Lead),
        _ => false,
    };

    private static bool IsChanged(EntityEntry entry, string property) => entry.State == EntityState.Modified && !Equals(entry.Property(property).OriginalValue, entry.Property(property).CurrentValue);
}
