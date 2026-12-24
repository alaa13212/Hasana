using Hasana.Domain.Comments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Tasks;

internal sealed class MentionRelating(IWorkChanges changes, ITaskAccess tasks, IRelatedTaskLinks links) : IMentionRelating
{
    public async Task RelateMentionedTasksAsync(IReadOnlyCollection<MentioningTask> mentioning, CancellationToken cancellationToken)
    {
        List<TaskPair> mentioned = mentioning.SelectMany(task => task.Mentions.IdsOf(MentionKind.Task), (task, otherId) => new TaskPair(task.TaskId, otherId)).ToList();
        if (mentioned.Count == 0)
            return;

        await links.RelateAllAsync(await tasks.FindLinkableAsync(mentioned, cancellationToken), isRecorded: true, cancellationToken);
        await changes.SaveSoFarAsync(cancellationToken);
    }
}
