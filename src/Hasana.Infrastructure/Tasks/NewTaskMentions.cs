using Hasana.Domain.Comments;
using Hasana.Domain.Tasks;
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
        Dictionary<long, IReadOnlyList<MentionLink>> mentions = described.ToDictionary(task => task.Id, task => task.Description.Mentions())
            .Where(task => task.Value.Count > 0).ToDictionary();
        if (mentions.Count == 0)
            return;

        long[] held = mentions.SelectMany(task => task.Value.IdsOf(MentionKind.Task)).Concat(mentions.Keys).Distinct().ToArray();
        await changes.ChangeTasksAsync(held, async () =>
        {
            List<TaskItem> tasks = await db.Tasks.Where(task => mentions.Keys.Contains(task.Id)).OrderBy(task => task.Id).ToListAsync(cancellationToken);
            foreach (TaskItem task in tasks)
            {
                await following.FollowMentionedPeopleAsync(task.Id, mentions[task.Id], cancellationToken);
                await notices.ProduceNewTaskMentionsAsync(task, cancellationToken);
                await relating.RelateMentionedTasksAsync(task.Id, mentions[task.Id], cancellationToken);
            }
        }, cancellationToken);
    }
}
