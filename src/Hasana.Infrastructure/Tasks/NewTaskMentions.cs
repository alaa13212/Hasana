using Hasana.Domain.Comments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class NewTaskMentions(HasanaDbContext db, IWorkChanges changes, IMentionFollowing following, IMentionRelating relating, INoticeProducer notices) : INewTaskMentions
{
    public async Task SettleAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken)
    {
        var described = await db.Tasks.Where(task => taskIds.Contains(task.Id) && task.Description != string.Empty)
            .OrderBy(task => task.Id).Select(task => new { task.Id, task.Description }).ToListAsync(cancellationToken);
        List<MentioningTask> mentioning = described.Select(task => new MentioningTask(task.Id, task.Description.Mentions(cancellationToken))).Where(task => task.Mentions.Count > 0).ToList();
        if (mentioning.Count == 0)
            return;

        long[] mentioningIds = mentioning.Select(task => task.TaskId).ToArray();
        long[] held = mentioning.SelectMany(task => task.Mentions).IdsOf(MentionKind.Task).Union(mentioningIds).ToArray();
        await changes.ChangeTasksAsync(held, async () =>
        {
            List<long> standing = await db.Tasks.Where(task => mentioningIds.Contains(task.Id)).Select(task => task.Id).ToListAsync(cancellationToken);
            await following.FollowMentionedPeopleAsync(mentioning, cancellationToken);
            await notices.ProduceNewTaskMentionsAsync(mentioning.Where(task => standing.Contains(task.TaskId)).ToList(), cancellationToken);
            await relating.RelateMentionedTasksAsync(mentioning, cancellationToken);
        }, cancellationToken);
    }
}
