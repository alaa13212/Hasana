using Hasana.Application.LiveUpdates;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.LiveUpdates;

internal sealed class LiveReach(IChangePublisher publisher, ILogger<LiveReach> logger) : ILiveReach
{
    private static readonly TimeSpan PUBLISH_TIMEOUT = TimeSpan.FromSeconds(5);

    private readonly List<LiveItem> _uncommitted = new();

    public async Task<IReadOnlyList<LiveItem>> ReachOfSaveAsync(HasanaDbContext db, CancellationToken cancellationToken)
    {
        EntityEntry[] entries = db.ChangeTracker.Entries()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToArray();
        if (entries.Length == 0)
            return [];

        SaveReach reach = new();
        foreach (EntityEntry entry in entries)
            CollectEntry(entry, reach);

        if (reach.TaskIds.Count > 0)
        {
            long[] distinctTaskIds = reach.TaskIds.Distinct().ToArray();
            List<long> projectIds = await db.TaskHomes.AsNoTracking()
                .Where(home => distinctTaskIds.Contains(home.TaskId))
                .Select(home => home.ProjectId)
                .Distinct()
                .ToListAsync(cancellationToken);
            foreach (long projectId in projectIds)
                reach.Items.Add(new LiveItem(LiveItemKind.Project, projectId));
        }

        if (reach.TeamIds.Count > 0)
            reach.Items.UnionWith(await ReachOfTeamsAsync(db, reach.TeamIds.Distinct().ToArray(), cancellationToken));

        return reach.Items.ToList();
    }

    public Task<IReadOnlyList<LiveItem>> ReachOfTeamAsync(HasanaDbContext db, long teamId, CancellationToken cancellationToken) =>
        ReachOfTeamsAsync(db, [teamId], cancellationToken);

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

    private static void CollectEntry(EntityEntry entry, SaveReach reach)
    {
        switch (entry.Entity)
        {
            case Project project:
                reach.Items.Add(LiveItem.ProjectList);
                reach.Items.Add(new LiveItem(LiveItemKind.Project, project.Id));
                break;
            case ProjectMember member:
                reach.Items.Add(LiveItem.ProjectList);
                reach.Items.Add(new LiveItem(LiveItemKind.Project, member.ProjectId));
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
                break;
            case ITaskScoped scoped:
                reach.Items.Add(new LiveItem(LiveItemKind.Task, scoped.TaskId));
                break;
            case TaskItem:
                CollectTask(entry, reach);
                break;
            case TeamMembership membership:
                reach.TeamIds.Add(membership.TeamId);
                break;
            case Team team:
                reach.TeamIds.Add(team.Id);
                break;
        }
    }

    private static void CollectTask(EntityEntry entry, SaveReach reach)
    {
        TaskItem task = (TaskItem)entry.Entity;
        reach.Items.Add(new LiveItem(LiveItemKind.Task, task.Id));
        reach.Items.Add(new LiveItem(LiveItemKind.Project, task.ProjectId));
        reach.TaskIds.Add(task.Id);
        if (task.AssigneeTeamId is { } teamId)
            reach.Items.Add(new LiveItem(LiveItemKind.Intake, teamId));

        if (entry.State == EntityState.Modified && entry.Property(nameof(TaskItem.AssigneeTeamId)).OriginalValue is long oldTeamId)
            reach.Items.Add(new LiveItem(LiveItemKind.Intake, oldTeamId));

        if (task.ParentId is { } parentId)
        {
            reach.Items.Add(new LiveItem(LiveItemKind.Task, parentId));
            reach.TaskIds.Add(parentId);
        }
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

        public List<long> TeamIds { get; } = new();
    }
}
