using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskTagging(HasanaDbContext db, IActivityLog activity) : ITaskTagging
{
    public async Task PutOnAsync(long tagId, IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken)
    {
        List<long> taggedIds = await db.TaskTags.Where(tag => tag.TagId == tagId && taskIds.Contains(tag.TaskId)).Select(tag => tag.TaskId).ToListAsync(cancellationToken);
        long[] untaggedIds = taskIds.Except(taggedIds).Order().ToArray();
        if (untaggedIds.Length == 0)
            return;

        db.TaskTags.AddRange(untaggedIds.Select(taskId => new TaskTag { TaskId = taskId, TagId = tagId }));
        activity.RecordAll(untaggedIds, new ActivityChange(ActivityKind.TagAdded, To: await ReadNameAsync(tagId, cancellationToken), TargetId: tagId));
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
