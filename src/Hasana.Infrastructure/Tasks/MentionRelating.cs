using Hasana.Domain.Comments;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Tasks;

internal sealed class MentionRelating(IWorkChanges changes, ITaskAccess tasks, IRelatedTaskLinks links) : IMentionRelating
{
    public async Task RelateMentionedTasksAsync(long taskId, IReadOnlyList<MentionLink> mentions, CancellationToken cancellationToken)
    {
        long[] mentioned = mentions.IdsOf(MentionKind.Task);
        if (mentioned.Length == 0)
            return;

        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        IReadOnlySet<long> linkable = await tasks.FindLinkableAsync(task, mentioned, cancellationToken);
        foreach (long otherId in mentioned.Where(linkable.Contains))
        {
            if (await links.CheckAsync(taskId, otherId, cancellationToken) is not null)
                continue;

            await links.RelateAsync(taskId, otherId, cancellationToken);
            await changes.SaveSoFarAsync(cancellationToken);
        }
    }
}
