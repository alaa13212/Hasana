using System.Data.Common;
using Hasana.Application.LiveUpdates;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.LiveUpdates;

/// <summary>Tells everyone watching the projects, sections and tasks a save changed once the change has committed.</summary>
internal sealed class ChangePublishingInterceptor(IChangePublisher publisher, ILogger<ChangePublishingInterceptor> logger) : SaveChangesInterceptor, IDbTransactionInterceptor
{
    private static readonly TimeSpan PUBLISH_TIMEOUT = TimeSpan.FromSeconds(5);

    private readonly List<object> _changed = new();

    private readonly List<LiveItem> _left = new();

    /// <summary>What the saves of the open transaction changed, to publish when it commits.</summary>
    private readonly List<LiveItem> _uncommitted = new();

    public static ChangePublishingInterceptor Create(IServiceProvider provider) =>
        new(provider.GetRequiredService<IChangePublisher>(), provider.GetRequiredService<ILogger<ChangePublishingInterceptor>>());

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        _changed.Clear();
        _changed.AddRange(eventData.Context!.ChangeTracker.Entries()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(entry => entry.Entity)
            .Where(entity => ItemsOf(entity).Any()));
        _left.Clear();
        _left.AddRange(eventData.Context.ChangeTracker.Entries<TaskItem>()
            .Where(entry => entry.State == EntityState.Modified)
            .Select(entry => entry.Property(task => task.AssigneeTeamId).OriginalValue)
            .OfType<long>()
            .Select(teamId => new LiveItem(LiveItemKind.Intake, teamId)));
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        List<LiveItem> items = _changed.SelectMany(ItemsOf).Concat(_left).Distinct().ToList();
        _changed.Clear();
        if (eventData.Context!.Database.CurrentTransaction is null)
            Publish(items);
        else
            _uncommitted.AddRange(items);

        return ValueTask.FromResult(result);
    }

    public ValueTask<DbTransaction> TransactionStartedAsync(DbConnection connection, TransactionEndEventData eventData, DbTransaction result, CancellationToken cancellationToken = default)
    {
        _uncommitted.Clear();
        return ValueTask.FromResult(result);
    }

    public Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Publish(_uncommitted.Distinct().ToList());
        _uncommitted.Clear();
        return Task.CompletedTask;
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        _changed.Clear();
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    private static IEnumerable<LiveItem> ItemsOf(object entity)
    {
        switch (entity)
        {
            case Project project:
                yield return LiveItem.ProjectList;
                yield return new LiveItem(LiveItemKind.Project, project.Id);
                break;
            case Section section:
                yield return new LiveItem(LiveItemKind.Project, section.ProjectId);
                break;
            case CustomField field:
                yield return new LiveItem(LiveItemKind.ProjectFields, field.ProjectId);
                break;
            case CustomFieldOption { CustomField: { } owner }:
                yield return new LiveItem(LiveItemKind.ProjectFields, owner.ProjectId);
                break;
            case Tag tag:
                foreach (ProjectTag listing in tag.Listings)
                    yield return new LiveItem(LiveItemKind.ProjectTags, listing.ProjectId);

                break;
            case ProjectTag listing:
                yield return new LiveItem(LiveItemKind.ProjectTags, listing.ProjectId);
                foreach (ProjectTag other in listing.Tag.Listings)
                    yield return new LiveItem(LiveItemKind.ProjectTags, other.ProjectId);

                break;
            case TaskHome home:
                yield return new LiveItem(LiveItemKind.Task, home.TaskId);
                yield return new LiveItem(LiveItemKind.Project, home.ProjectId);
                break;
            case ITaskScoped scoped:
                yield return new LiveItem(LiveItemKind.Task, scoped.TaskId);
                break;
            case TaskItem task:
                yield return new LiveItem(LiveItemKind.Task, task.Id);
                yield return new LiveItem(LiveItemKind.Project, task.ProjectId);
                if (task.AssigneeTeamId is { } teamId)
                    yield return new LiveItem(LiveItemKind.Intake, teamId);

                if (task.ParentId is { } parentId)
                    yield return new LiveItem(LiveItemKind.Task, parentId);

                break;
        }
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
}
