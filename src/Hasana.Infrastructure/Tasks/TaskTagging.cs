using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskTagging(HasanaDbContext db, IActivityLog activity) : ITaskTagging
{
    public async Task PutOnAsync(IReadOnlyCollection<long> tagIds, IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken)
    {
        if (tagIds.Count == 0 || taskIds.Count == 0)
            return;

        Dictionary<long, string> names = await db.Tags.Where(tag => tagIds.Contains(tag.Id)).ToDictionaryAsync(tag => tag.Id, tag => tag.Name, cancellationToken);
        ILookup<long, long> taggedIds = (await db.TaskTags.AsNoTracking().Where(tag => tagIds.Contains(tag.TagId) && taskIds.Contains(tag.TaskId)).ToListAsync(cancellationToken))
            .ToLookup(tag => tag.TagId, tag => tag.TaskId);
        foreach (long tagId in tagIds.Order())
        {
            long[] untaggedIds = taskIds.Except(taggedIds[tagId]).Order().ToArray();
            db.TaskTags.AddRange(untaggedIds.Select(taskId => new TaskTag { TaskId = taskId, TagId = tagId }));
            activity.RecordAll(untaggedIds, new ActivityChange(ActivityKind.TagAdded, To: names[tagId], TargetId: tagId));
        }
    }

    public async Task TakeOffAsync(long tagId, IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken)
    {
        List<TaskTag> worn = await db.TaskTags.Where(tag => tag.TagId == tagId && taskIds.Contains(tag.TaskId)).ToListAsync(cancellationToken);
        if (worn.Count == 0)
            return;

        db.TaskTags.RemoveRange(worn);
        activity.RecordAll(worn.Select(tag => tag.TaskId).Order(), new ActivityChange(ActivityKind.TagRemoved, From: await ReadNameAsync(tagId, cancellationToken), TargetId: tagId));
    }

    private Task<string> ReadNameAsync(long tagId, CancellationToken cancellationToken) =>
        db.Tags.Where(tag => tag.Id == tagId).Select(tag => tag.Name).SingleAsync(cancellationToken);
}
