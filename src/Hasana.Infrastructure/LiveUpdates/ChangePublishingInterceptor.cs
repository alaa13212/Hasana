using Hasana.Application.LiveUpdates;
using Hasana.Domain.Activity;
using Hasana.Domain.Comments;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.LiveUpdates;

/// <summary>Tells everyone watching the projects, sections and tasks a save changed once it has committed.</summary>
internal sealed class ChangePublishingInterceptor(IChangePublisher publisher, ILogger<ChangePublishingInterceptor> logger) : SaveChangesInterceptor
{
    private static readonly TimeSpan PUBLISH_TIMEOUT = TimeSpan.FromSeconds(5);

    private readonly List<object> _changed = new();

    public static ChangePublishingInterceptor Create(IServiceProvider provider) =>
        new(provider.GetRequiredService<IChangePublisher>(), provider.GetRequiredService<ILogger<ChangePublishingInterceptor>>());

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        _changed.Clear();
        _changed.AddRange(eventData.Context!.ChangeTracker.Entries()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(entry => entry.Entity)
            .Where(entity => entity is Project or Section or TaskItem or TaskHome or TaskFieldValue or TaskTag or TaskFollower or Comment or TaskActivity));
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        List<LiveItem> items = _changed.SelectMany(ItemsOf).Distinct().ToList();
        _changed.Clear();
        _ = Task.Run(() => PublishAsync(items), CancellationToken.None);
        return ValueTask.FromResult(result);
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
            case TaskFieldValue value:
                yield return new LiveItem(LiveItemKind.Task, value.TaskId);
                break;
            case TaskTag tag:
                yield return new LiveItem(LiveItemKind.Task, tag.TaskId);
                break;
            case TaskFollower follower:
                yield return new LiveItem(LiveItemKind.Task, follower.TaskId);
                break;
            case TaskHome home:
                yield return new LiveItem(LiveItemKind.Task, home.TaskId);
                yield return new LiveItem(LiveItemKind.Project, home.ProjectId);
                break;
            case Comment comment:
                yield return new LiveItem(LiveItemKind.Task, comment.TaskId);
                break;
            case TaskActivity activity:
                yield return new LiveItem(LiveItemKind.Task, activity.TaskId);
                break;
            case TaskItem task:
                yield return new LiveItem(LiveItemKind.Task, task.Id);
                yield return new LiveItem(LiveItemKind.Project, task.ProjectId);
                if (task.ParentId is { } parentId)
                    yield return new LiveItem(LiveItemKind.Task, parentId);

                break;
        }
    }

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
