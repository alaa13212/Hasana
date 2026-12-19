using Hasana.Application.Visibility;
using Hasana.Domain.Comments;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class MentionRelating(HasanaDbContext db, IWorkChanges changes, ITaskAccess tasks, IRelatedTaskLinks links, IVisibility visibility) : IMentionRelating
{
    public async Task RelateMentionedTasksAsync(long taskId, IReadOnlyList<MentionLink> mentions, CancellationToken cancellationToken)
    {
        long[] mentioned = mentions.TaskIds();
        if (mentioned.Length == 0)
            return;

        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        bool canChangeTask = await tasks.CanChangeAsync(task, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        Dictionary<long, TaskItem> readable = await db.Tasks.Include(other => other.Project).Where(scope.Tasks).Where(other => mentioned.Contains(other.Id))
            .ToDictionaryAsync(other => other.Id, cancellationToken);
        foreach (long otherId in mentioned)
        {
            if (!readable.TryGetValue(otherId, out TaskItem? other) || (!canChangeTask && !await tasks.CanChangeAsync(other, cancellationToken)))
                continue;

            if (await links.CheckAsync(taskId, otherId, cancellationToken) is not null)
                continue;

            await links.RelateAsync(taskId, otherId, cancellationToken);
            await changes.SaveSoFarAsync(cancellationToken);
        }
    }
}
