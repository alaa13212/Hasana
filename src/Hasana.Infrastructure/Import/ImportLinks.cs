using Hasana.Domain.Comments;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class ImportLinks(HasanaDbContext db, IImportedWork imported, IMarkdownText markdown) : IImportLinks
{
    /// <summary>How many tasks with links are changed at once.</summary>
    private const int TASKS_PER_PAGE = 100;

    public async Task LinkAsync(long loadId, CancellationToken cancellationToken)
    {
        long after = 0;
        while (true)
        {
            long previous = after;
            long[] page = await db.Tasks.AsNoTracking()
                .Where(task => task.ImportLoadId == loadId && task.Id > previous
                               && (task.Description.Contains(AsanaTaskLinks.HOST) || db.Comments.Any(comment => comment.TaskId == task.Id && comment.Body.Contains(AsanaTaskLinks.HOST))))
                .OrderBy(task => task.Id).Select(task => task.Id).Take(TASKS_PER_PAGE).ToArrayAsync(cancellationToken);
            if (page.Length == 0)
                return;

            await imported.ChangeTasksAsync(new ImportedTasks(loadId, page), () => LinkPageAsync(page, cancellationToken), cancellationToken);
            after = page[^1];
        }
    }

    /// <summary>Writes the links of the tasks with the ids <paramref name="taskIds" /> as Mentions and relates what they mention.</summary>
    private async Task LinkPageAsync(long[] taskIds, CancellationToken cancellationToken)
    {
        List<TaskItem> tasks = await db.Tasks.Where(task => taskIds.Contains(task.Id) && task.Description.Contains(AsanaTaskLinks.HOST)).ToListAsync(cancellationToken);
        List<Comment> comments = await db.Comments.Where(comment => taskIds.Contains(comment.TaskId) && comment.Body.Contains(AsanaTaskLinks.HOST)).OrderBy(comment => comment.Id)
            .ToListAsync(cancellationToken);
        Dictionary<string, long> taskIdsByGid = await TaskIdsAsync(tasks.Select(task => task.Description).Concat(comments.Select(comment => comment.Body)), cancellationToken);
        if (taskIdsByGid.Count == 0)
            return;

        List<TaskPair> mentioned = new();
        foreach (TaskItem task in tasks)
        {
            task.Describe(StoredText.Of(AsanaTaskLinks.ToMentions(task.Description, taskIdsByGid), markdown));
            mentioned.AddRange(TaskMentions(task.Description).Select(otherId => new TaskPair(task.Id, otherId)));
        }

        foreach (Comment comment in comments)
        {
            comment.Write(StoredText.Of(AsanaTaskLinks.ToMentions(comment.Body, taskIdsByGid), markdown));
            long[] others = TaskMentions(comment.Body);
            comment.Mentions.AddRange(others.Select(otherId => new Mention { Kind = MentionKind.Task, TargetId = otherId }));
            mentioned.AddRange(others.Select(otherId => new TaskPair(comment.TaskId, otherId)));
        }

        await RelateAsync(mentioned.Where(pair => pair.TaskId != pair.OtherId).Select(pair => pair.Unordered()).Distinct().ToList(), cancellationToken);
    }

    /// <summary>The ids of the Hasana tasks the Asana tasks linked in <paramref name="texts" /> became, by Asana id.</summary>
    private async Task<Dictionary<string, long>> TaskIdsAsync(IEnumerable<string> texts, CancellationToken cancellationToken)
    {
        string[] gids = texts.SelectMany(AsanaTaskLinks.GidsIn).Distinct().ToArray();
        if (gids.Length == 0)
            return new Dictionary<string, long>();

        return (await db.Tasks.AsNoTracking().Where(task => task.AsanaGid != null && gids.Contains(task.AsanaGid)).OrderBy(task => task.Id)
                .Select(task => new { task.Id, Gid = task.AsanaGid! }).ToListAsync(cancellationToken))
            .DistinctBy(task => task.Gid).ToDictionary(task => task.Gid, task => task.Id);
    }

    /// <summary>Relates each of <paramref name="pairs" /> that may be related and is not yet, leaving out a task and its own subtasks and a task already related to its most.</summary>
    private async Task RelateAsync(List<TaskPair> pairs, CancellationToken cancellationToken)
    {
        if (pairs.Count == 0)
            return;

        long[] involved = pairs.SelectMany(pair => new[] { pair.TaskId, pair.OtherId }).Distinct().ToArray();
        HashSet<TaskPair> kin = (await db.TaskAncestors.AsNoTracking().Where(above => involved.Contains(above.TaskId) && involved.Contains(above.AncestorId))
            .Select(above => new TaskPair(above.TaskId, above.AncestorId)).ToListAsync(cancellationToken)).Select(pair => pair.Unordered()).ToHashSet();
        HashSet<TaskPair> related = (await db.RelatedTasks.AsNoTracking().Where(link => involved.Contains(link.TaskId) && involved.Contains(link.RelatedId))
            .Select(link => new TaskPair(link.TaskId, link.RelatedId)).ToListAsync(cancellationToken)).Select(pair => pair.Unordered()).ToHashSet();
        Dictionary<long, int> counts = await db.RelatedTasks.AsNoTracking().Where(link => involved.Contains(link.TaskId)).GroupBy(link => link.TaskId)
            .Select(links => new { TaskId = links.Key, Count = links.Count() }).ToDictionaryAsync(links => links.TaskId, links => links.Count, cancellationToken);
        foreach (TaskPair pair in pairs.Where(pair => !kin.Contains(pair) && !related.Contains(pair)))
        {
            if (counts.GetValueOrDefault(pair.TaskId) >= RelatedTask.MAX_PER_TASK || counts.GetValueOrDefault(pair.OtherId) >= RelatedTask.MAX_PER_TASK)
                continue;

            db.RelatedTasks.AddRange(new RelatedTask { TaskId = pair.TaskId, RelatedId = pair.OtherId }, new RelatedTask { TaskId = pair.OtherId, RelatedId = pair.TaskId });
            counts[pair.TaskId] = counts.GetValueOrDefault(pair.TaskId) + 1;
            counts[pair.OtherId] = counts.GetValueOrDefault(pair.OtherId) + 1;
        }
    }

    /// <summary>The ids of the tasks <paramref name="text" /> mentions.</summary>
    private static long[] TaskMentions(string text) => text.Mentions().IdsOf(MentionKind.Task);

    /// <summary>A task and another task it mentions.</summary>
    private readonly record struct TaskPair(long TaskId, long OtherId)
    {
        /// <summary>The pair with the lower id first, the same whichever task named the other.</summary>
        public TaskPair Unordered() => TaskId < OtherId ? this : new TaskPair(OtherId, TaskId);
    }
}
