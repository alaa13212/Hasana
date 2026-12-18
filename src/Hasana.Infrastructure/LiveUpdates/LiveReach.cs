using Hasana.Application.LiveUpdates;
using Hasana.Domain.Attachments;
using Hasana.Domain.Drafts;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.LiveUpdates;

internal sealed class LiveReach(IChangePublisher publisher, ILogger<LiveReach> logger) : ILiveReach
{
    private static readonly TimeSpan PUBLISH_TIMEOUT = TimeSpan.FromSeconds(5);

    private readonly List<LiveItem> _uncommitted = new();

    public IReadOnlyList<PendingChange> CaptureSave(HasanaDbContext db) =>
        db.ChangeTracker.Entries()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(ToPendingChange)
            .ToArray();

    public async Task<IReadOnlyList<LiveItem>> ResolveSaveAsync(HasanaDbContext db, IReadOnlyList<PendingChange> changes, CancellationToken cancellationToken)
    {
        if (changes.Count == 0)
            return [];

        SaveReach reach = new();
        foreach (PendingChange change in changes)
            CollectChange(change, reach);

        if (reach.ReviewerDeliverableIds.Count > 0)
        {
            long[] deliverableIds = reach.ReviewerDeliverableIds.Distinct().ToArray();
            List<long> reviewerTaskIds = await db.Deliverables.AsNoTracking()
                .Where(deliverable => deliverableIds.Contains(deliverable.Id))
                .Select(deliverable => deliverable.Review.TaskId)
                .Distinct()
                .ToListAsync(cancellationToken);
            foreach (long taskId in reviewerTaskIds)
            {
                reach.Items.Add(new LiveItem(LiveItemKind.Task, taskId));
                reach.DescendantRoots.Add(taskId);
            }
        }

        if (reach.TaskIds.Count > 0)
        {
            long[] distinctTaskIds = reach.TaskIds.Distinct().ToArray();
            List<long> ancestorIds = await db.TaskAncestors.AsNoTracking()
                .Where(above => distinctTaskIds.Contains(above.TaskId))
                .Select(above => above.AncestorId)
                .Distinct()
                .ToListAsync(cancellationToken);
            long[] allTaskIds = distinctTaskIds.Concat(ancestorIds).Distinct().ToArray();
            List<long> projectIds = await db.TaskHomes.AsNoTracking().IgnoreQueryFilters()
                .Where(home => allTaskIds.Contains(home.TaskId))
                .Select(home => home.ProjectId)
                .Distinct()
                .ToListAsync(cancellationToken);
            foreach (long projectId in projectIds)
                reach.Items.Add(new LiveItem(LiveItemKind.Project, projectId));
        }

        if (reach.DescendantRoots.Count > 0)
        {
            long[] rootTaskIds = reach.DescendantRoots.Distinct().ToArray();
            List<long> descendantIds = await db.TaskAncestors.AsNoTracking()
                .Where(above => rootTaskIds.Contains(above.AncestorId))
                .Select(above => above.TaskId)
                .Distinct()
                .ToListAsync(cancellationToken);
            foreach (long descendantId in descendantIds)
                reach.Items.Add(new LiveItem(LiveItemKind.Task, descendantId));
        }

        if (reach.TeamIds.Count > 0)
            reach.Items.UnionWith(await ReachOfTeamsAsync(db, reach.TeamIds.Distinct().ToArray(), cancellationToken));

        return reach.Items.ToList();
    }

    public async Task<IReadOnlyList<LiveItem>> ReachOfTasksAsync(HasanaDbContext db, TaskReach tasks, CancellationToken cancellationToken)
    {
        List<long> projectIds = await db.TaskHomes.IgnoreQueryFilters().Where(home => tasks.TaskIds.Contains(home.TaskId)).Select(home => home.ProjectId).Distinct().ToListAsync(cancellationToken);
        List<long> teamIds = await db.Tasks.IgnoreQueryFilters().Where(task => tasks.TaskIds.Contains(task.Id) && task.AssigneeTeamId != null).Select(task => task.AssigneeTeamId!.Value).Distinct().ToListAsync(cancellationToken);
        return
        [
            LiveItem.ProjectList,
            new LiveItem(LiveItemKind.Project, tasks.ProjectId),
            .. projectIds.Select(id => new LiveItem(LiveItemKind.Project, id)),
            .. teamIds.Select(id => new LiveItem(LiveItemKind.Intake, id)),
            .. tasks.TaskIds.Select(id => new LiveItem(LiveItemKind.Task, id)),
        ];
    }

    public IReadOnlyList<LiveItem> ProjectAccess(long projectId) =>
        [LiveItem.ProjectList, new LiveItem(LiveItemKind.Project, projectId)];

    public IReadOnlyList<LiveItem> HandOver(HandOver handOver) =>
        [
            new LiveItem(LiveItemKind.Project, handOver.FromProjectId),
            new LiveItem(LiveItemKind.Project, handOver.ToProjectId),
            .. handOver.TaskIds.Select(id => new LiveItem(LiveItemKind.Task, id)),
        ];

    public async Task RecordTeamAsync(HasanaDbContext db, long teamId, CancellationToken cancellationToken) =>
        Record(db, await ReachOfTeamsAsync(db, [teamId], cancellationToken));

    public void Record(HasanaDbContext db, IEnumerable<LiveItem> items)
    {
        if (db.Database.CurrentTransaction is null)
            Publish(items.Distinct().ToList());
        else
            _uncommitted.AddRange(items);
    }

    public void Clear() => _uncommitted.Clear();

    public void PublishCommitted()
    {
        List<LiveItem> items = _uncommitted.Distinct().ToList();
        _uncommitted.Clear();
        Publish(items);
    }

    private static PendingChange ToPendingChange(EntityEntry entry)
    {
        if (entry is not { Entity: TaskItem, State: EntityState.Modified })
            return new PendingChange(entry.Entity, entry.State);

        long? originalAssigneeTeamId = entry.Property(nameof(TaskItem.AssigneeTeamId)).OriginalValue as long?;
        bool isVisibilityChanged = IsPropertyChanged(entry, nameof(TaskItem.AssigneeId))
                                   || IsPropertyChanged(entry, nameof(TaskItem.AssigneeTeamId))
                                   || IsPropertyChanged(entry, nameof(TaskItem.RequesterId));
        return new PendingChange(entry.Entity, entry.State, originalAssigneeTeamId, isVisibilityChanged);
    }

    private static bool IsPropertyChanged(EntityEntry entry, string propertyName)
    {
        PropertyEntry property = entry.Property(propertyName);
        return !Equals(property.OriginalValue, property.CurrentValue);
    }

    private static void CollectChange(PendingChange change, SaveReach reach)
    {
        switch (change.Entity)
        {
            case Project project:
                reach.Items.Add(LiveItem.ProjectList);
                reach.Items.Add(new LiveItem(LiveItemKind.Project, project.Id));
                break;
            case ProjectMember member:
                reach.Items.Add(LiveItem.ProjectList);
                reach.Items.Add(new LiveItem(LiveItemKind.Project, member.ProjectId));
                break;
            case ProjectRequiredReviewer reviewer:
                reach.Items.Add(new LiveItem(LiveItemKind.Project, reviewer.ProjectId));
                break;
            case Section section:
                reach.Items.Add(new LiveItem(LiveItemKind.Project, section.ProjectId));
                break;
            case CustomField field:
                reach.Items.Add(new LiveItem(LiveItemKind.ProjectFields, field.ProjectId));
                break;
            case CustomFieldOption { CustomField: { } owner }:
                reach.Items.Add(new LiveItem(LiveItemKind.ProjectFields, owner.ProjectId));
                break;
            case Tag tag:
                foreach (ProjectTag listing in tag.Listings)
                    reach.Items.Add(new LiveItem(LiveItemKind.ProjectTags, listing.ProjectId));

                break;
            case ProjectTag listing:
                reach.Items.Add(new LiveItem(LiveItemKind.ProjectTags, listing.ProjectId));
                foreach (ProjectTag other in listing.Tag.Listings)
                    reach.Items.Add(new LiveItem(LiveItemKind.ProjectTags, other.ProjectId));

                break;
            case TaskHome home:
                reach.Items.Add(new LiveItem(LiveItemKind.Task, home.TaskId));
                reach.Items.Add(new LiveItem(LiveItemKind.Project, home.ProjectId));
                reach.DescendantRoots.Add(home.TaskId);
                break;
            case Draft draft:
                reach.Items.Add(new LiveItem(LiveItemKind.Drafts, draft.AuthorId));
                break;
            case InboxItem item:
                reach.Items.Add(new LiveItem(LiveItemKind.Inbox, item.RecipientId));
                break;
            case Attachment { IsDraft: true } upload:
                reach.Items.Add(new LiveItem(LiveItemKind.Drafts, upload.AddedById));
                break;
            case ITaskScoped scoped:
                reach.Items.Add(new LiveItem(LiveItemKind.Task, scoped.TaskId));
                if (scoped is TaskFollower or DecisionRequest)
                    reach.DescendantRoots.Add(scoped.TaskId);

                break;
            case ReviewReviewer reviewer:
                if (reviewer.Deliverable is { Review: { } review })
                {
                    reach.Items.Add(new LiveItem(LiveItemKind.Task, review.TaskId));
                    reach.DescendantRoots.Add(review.TaskId);
                }
                else
                    reach.ReviewerDeliverableIds.Add(reviewer.DeliverableId);

                break;
            case TaskItem:
                CollectTask(change, reach);
                break;
            case TeamMembership membership:
                reach.TeamIds.Add(membership.TeamId);
                break;
            case Team team when change.State != EntityState.Added:
                reach.TeamIds.Add(team.Id);
                break;
        }
    }

    private static void CollectTask(PendingChange change, SaveReach reach)
    {
        TaskItem task = (TaskItem)change.Entity;
        reach.Items.Add(new LiveItem(LiveItemKind.Task, task.Id));
        reach.Items.Add(new LiveItem(LiveItemKind.Project, task.ProjectId));
        reach.TaskIds.Add(task.Id);
        if (task.AssigneeTeamId is { } teamId)
            reach.Items.Add(new LiveItem(LiveItemKind.Intake, teamId));

        if (change.OriginalAssigneeTeamId is { } oldTeamId)
            reach.Items.Add(new LiveItem(LiveItemKind.Intake, oldTeamId));

        if (task.ParentId is { } parentId)
        {
            reach.Items.Add(new LiveItem(LiveItemKind.Task, parentId));
            reach.TaskIds.Add(parentId);
        }

        if (change.IsTaskVisibilityChanged)
            reach.DescendantRoots.Add(task.Id);
    }

    private static async Task<IReadOnlyList<LiveItem>> ReachOfTeamsAsync(HasanaDbContext db, long[] rootTeamIds, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        long[] affectedTeams = tree.TeamIds.Where(id => rootTeamIds.Any(root => tree.IsSameOrBelow(id, root))).ToArray();
        if (affectedTeams.Length == 0)
            return [];

        List<long> privateProjectIds = await db.Projects.AsNoTracking()
            .Where(project => project.Visibility == ProjectVisibility.Private && affectedTeams.Contains(project.TeamId))
            .Select(project => project.Id)
            .ToListAsync(cancellationToken);
        if (privateProjectIds.Count == 0)
            return [];

        return [LiveItem.ProjectList, .. privateProjectIds.Select(id => new LiveItem(LiveItemKind.Project, id))];
    }

    /// <summary>Publishes the items without holding up the caller.</summary>
    private void Publish(List<LiveItem> items) => _ = Task.Run(() => PublishAsync(items), CancellationToken.None);

    /// <summary>Publishes the items, logging a failure.</summary>
    private async Task PublishAsync(List<LiveItem> items)
    {
        if (items.Count == 0)
            return;

        try
        {
            using CancellationTokenSource timeout = new(PUBLISH_TIMEOUT);
            await publisher.PublishAsync(items, timeout.Token);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Live updates could not be published for {Items} after a save; other browsers keep showing the old data until they refresh. If Hasana__Redis is set, check that its Redis server is reachable", string.Join(", ", items));
        }
    }

    private sealed class SaveReach
    {
        public HashSet<LiveItem> Items { get; } = new();

        public List<long> TaskIds { get; } = new();

        public List<long> DescendantRoots { get; } = new();

        public List<long> ReviewerDeliverableIds { get; } = new();

        public List<long> TeamIds { get; } = new();
    }
}
