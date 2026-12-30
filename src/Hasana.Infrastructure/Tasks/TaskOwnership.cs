using Hasana.Application.Jobs;
using Hasana.Domain.Activity;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.LiveUpdates;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.Rules;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskOwnership(HasanaDbContext db, IWorkChanges changes, ILiveReach reach, IActivityLog activity, IProjectActivityLog projectActivity, IRuleChecks rules, IChangeActor actor, IJobQueue jobs, TimeProvider clock) : ITaskOwnership
{
    public async Task<IReadOnlyList<long>> PassOnAsync(PassOn passOn, CancellationToken cancellationToken)
    {
        long[] taskIds = [.. passOn.TaskIds];
        IQueryable<TaskHome> others = db.TaskHomes.IgnoreQueryFilters().Where(home => taskIds.Contains(home.TaskId) && home.ProjectId != passOn.FromProjectId);
        if (passOn.IsDeletedProjectSkipped)
            others = others.Where(home => home.Project.DeletedAt == null);

        var homes = await others.Select(home => new { home.TaskId, home.ProjectId, IsDelivery = home.Project.Kind == ProjectKind.Delivery, home.Task.IsMilestone })
            .ToListAsync(cancellationToken);
        ILookup<long, long> toProject = homes.GroupBy(home => home.TaskId)
            .ToLookup(group => group.OrderByDescending(home => home.IsMilestone && home.IsDelivery).ThenBy(home => home.ProjectId).First().ProjectId, group => group.Key);
        foreach (IGrouping<long, long> group in toProject)
            await HandOverAsync(new HandOver(passOn.FromProjectId, group.Key, group.ToArray()) { JobActorId = passOn.JobActorId }, cancellationToken);

        return toProject.SelectMany(group => group).ToArray();
    }

    public async Task HandOverAsync(HandOver handOver, CancellationToken cancellationToken)
    {
        long[] roots = [.. handOver.TaskIds];
        long toProjectId = handOver.ToProjectId;
        long fromProjectId = handOver.FromProjectId;
        IQueryable<TaskItem> affected = db.Tasks.IgnoreQueryFilters().Where(task => roots.Contains(task.Id) || task.Ancestors.Any(above => roots.Contains(above.AncestorId)));
        long[] affectedIds = await affected.Select(task => task.Id).ToArrayAsync(cancellationToken);
        await changes.UpdateInBulkAsync(new BulkUpdate<TaskItem>(affected,
            setters => setters.SetProperty(task => task.ProjectId, toProjectId)
                .SetProperty(task => task.DeletedWithProjectId, task => task.DeletedWithProjectId == fromProjectId ? toProjectId : task.DeletedWithProjectId),
            await reach.ReachOfHandOverAsync(db, handOver with { TaskIds = affectedIds }, cancellationToken)), cancellationToken);
        await db.RequireOpenTasksOfTeamsInUseAsync(affectedIds, cancellationToken);
        await rules.QueueUsersAsync(new NamedThings(RuleThing.Task, affectedIds), cancellationToken);
        long[] stalledIds = await db.Tasks.IgnoreQueryFilters().PossiblyLeftToLeads().Where(task => affectedIds.Contains(task.Id)).Select(task => task.Id).ToArrayAsync(cancellationToken);
        if (stalledIds.Length > 0)
            await jobs.EnqueueAsync(new RecheckReviews { TaskIds = stalledIds }, cancellationToken);

        if (!await db.Projects.IgnoreQueryFilters().AnyAsync(project => project.Id == toProjectId && project.Kind != ProjectKind.Delivery, cancellationToken))
            return;

        List<TaskItem> stranded = await db.Tasks.IgnoreQueryFilters().Where(task => affectedIds.Contains(task.Id) && task.IsMilestone).ToListAsync(cancellationToken);
        if (stranded.Count > 0 && handOver.JobActorId is { } jobActorId)
            actor.RecordAs(jobActorId);

        foreach (TaskItem milestone in stranded)
        {
            activity.Record(milestone, new ActivityChange(ActivityKind.MilestoneUnmarked));
            projectActivity.Record(toProjectId, ProjectActivityChange.OfMilestone(ProjectActivityKind.MilestoneUnmarked, milestone));
            milestone.UnmarkMilestone(clock.GetUtcNow());
        }
    }
}
