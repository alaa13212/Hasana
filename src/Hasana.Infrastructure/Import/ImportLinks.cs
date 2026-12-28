using Hasana.Application.Import;
using Hasana.Domain.Comments;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class ImportLinks(HasanaDbContext db, IImportedWork imported, IRelatedTaskLinks links, IMarkdownText markdown) : IImportLinks
{
    /// <summary>How many tasks with links are changed at once.</summary>
    private const int TASKS_PER_PAGE = 100;

    /// <summary>The <see cref="TaskItem.DescriptionVersion" /> of a task whose description is still the one its load wrote.</summary>
    private const int IMPORTED_DESCRIPTION_VERSION = 1;

    public async Task LinkAsync(long loadId, CancellationToken cancellationToken)
    {
        long after = 0;
        while (await PageAfterAsync(loadId, after, cancellationToken) is { Length: > 0 } page)
        {
            ImportedTasks tasks = new(loadId, page);
            await imported.ChangeTasksAsync(tasks, () => LinkPageAsync(tasks, cancellationToken), cancellationToken);
            after = page[^1];
        }
    }

    public async Task<UnmadeImportLinks> UnmadeAsync(long loadId, ReadScope scope, CancellationToken cancellationToken)
    {
        List<UnmadeImportLink> shown = new();
        bool hasMore = false;
        long after = 0;
        while (shown.Count <= UnmadeImportLinks.MAX_SHOWN && await PageAfterAsync(loadId, after, cancellationToken) is { Length: > 0 } page)
        {
            List<TaskPair> unmade = await UnmadeInAsync(new ImportedTasks(loadId, page), cancellationToken);
            long[] involved = unmade.SelectMany(pair => new[] { pair.TaskId, pair.OtherId }).Distinct().ToArray();
            Dictionary<long, ImportedTaskView> readable = (await db.Tasks.AsNoTracking().Where(scope.Tasks).Where(task => involved.Contains(task.Id)).ToListAsync(cancellationToken))
                .ToDictionary(task => task.Id, ImportedTaskView.From);
            foreach (TaskPair pair in unmade)
            {
                if (readable.TryGetValue(pair.TaskId, out ImportedTaskView? task) && readable.TryGetValue(pair.OtherId, out ImportedTaskView? linked))
                    shown.Add(new UnmadeImportLink(task, linked));
                else
                    hasMore = true;
            }

            after = page[^1];
        }

        return new UnmadeImportLinks(shown.Take(UnmadeImportLinks.MAX_SHOWN).ToList(), hasMore || shown.Count > UnmadeImportLinks.MAX_SHOWN);
    }

    /// <summary>The ids of the next tasks the load with the id <paramref name="loadId" /> added after the id <paramref name="after" /> whose description or comments may hold links.</summary>
    private Task<long[]> PageAfterAsync(long loadId, long after, CancellationToken cancellationToken)
    {
        IQueryable<Comment> comments = LinkingCommentsOf(loadId);
        return db.Tasks.IgnoreQueryFilters().AsNoTracking()
            .Where(task => task.ImportLoadId == loadId && task.Id > after
                           && (task.Description.Contains(AsanaLinks.LINK_MARK) || comments.Any(comment => comment.TaskId == task.Id)))
            .OrderBy(task => task.Id).Select(task => task.Id).Take(TASKS_PER_PAGE).ToArrayAsync(cancellationToken);
    }

    /// <summary>The comments on any task that were written before the load with the id <paramref name="loadId" /> started and may hold links, which takes in those it brought in.</summary>
    private IQueryable<Comment> LinkingCommentsOf(long loadId) =>
        db.Comments.Where(comment => comment.Body.Contains(AsanaLinks.LINK_MARK) && db.ImportLoads.Any(load => load.Id == loadId && comment.CreatedAt < load.StartedAt));

    /// <summary>Each of <paramref name="tasks" /> paired with each Hasana task it still links to as an Asana task, once, in the order of the tasks.</summary>
    private async Task<List<TaskPair>> UnmadeInAsync(ImportedTasks tasks, CancellationToken cancellationToken)
    {
        long[] taskIds = tasks.TaskIds;
        List<(long TaskId, string Text)> texts = (await db.Tasks.IgnoreQueryFilters().AsNoTracking().Where(task => taskIds.Contains(task.Id))
                .Select(task => new { TaskId = task.Id, Text = task.Description }).ToListAsync(cancellationToken))
            .Select(row => (row.TaskId, row.Text))
            .Concat((await LinkingCommentsOf(tasks.LoadId).AsNoTracking().Where(comment => taskIds.Contains(comment.TaskId)).OrderBy(comment => comment.Id)
                    .Select(comment => new { comment.TaskId, Text = comment.Body }).ToListAsync(cancellationToken))
                .Select(row => (row.TaskId, row.Text)))
            .ToList();
        Dictionary<string, long> taskIdsByGid = await TaskIdsAsync(texts.Select(text => text.Text), cancellationToken);
        return texts.OrderBy(text => text.TaskId)
            .SelectMany(text => AsanaTaskLinks.GidsIn(text.Text).Where(taskIdsByGid.ContainsKey).Select(gid => new TaskPair(text.TaskId, taskIdsByGid[gid])))
            .Distinct().ToList();
    }

    /// <summary>
    ///     Writes the links in the texts of <paramref name="page" /> that nobody changed since the load wrote them as Mentions and relates what they newly mention, holding the
    ///     mentioned tasks too.
    /// </summary>
    private async Task LinkPageAsync(ImportedTasks page, CancellationToken cancellationToken)
    {
        long[] taskIds = page.TaskIds;
        List<TaskItem> tasks = await db.Tasks.IgnoreQueryFilters()
            .Where(task => taskIds.Contains(task.Id) && task.DescriptionVersion == IMPORTED_DESCRIPTION_VERSION && task.Description.Contains(AsanaLinks.LINK_MARK))
            .ToListAsync(cancellationToken);
        List<Comment> comments = await LinkingCommentsOf(page.LoadId).Where(comment => taskIds.Contains(comment.TaskId) && comment.EditedAt == null).OrderBy(comment => comment.Id)
            .ToListAsync(cancellationToken);
        List<string> texts = [.. tasks.Select(task => task.Description), .. comments.Select(comment => comment.Body)];
        Dictionary<string, long> taskIdsByGid = await TaskIdsAsync(texts, cancellationToken);
        Dictionary<string, long> projectIdsByGid = await db.ReadAsanaProjectIdsAsync(texts, cancellationToken);
        if (taskIdsByGid.Count == 0 && projectIdsByGid.Count == 0)
            return;

        await imported.HoldTasksAsync(taskIdsByGid.Values.Distinct().Order().ToArray(), cancellationToken);
        List<TaskPair> mentioned = new();
        foreach (TaskItem task in tasks)
        {
            string before = task.Description;
            task.Describe(Linked(before));
            mentioned.AddRange(NewMentions(before, task.Description).Where(link => link.Kind == MentionKind.Task).Select(link => new TaskPair(task.Id, link.Id)));
        }

        foreach (Comment comment in comments)
        {
            string before = comment.Body;
            comment.Write(Linked(before));
            List<MentionLink> added = NewMentions(before, comment.Body);
            comment.Mentions.AddRange(added.Select(link => link.ToMention()));
            mentioned.AddRange(added.Where(link => link.Kind == MentionKind.Task).Select(link => new TaskPair(comment.TaskId, link.Id)));
        }

        await links.RelateAllAsync(await LiveAsync(mentioned, cancellationToken), isRecorded: false, cancellationToken);

        StoredText Linked(string text) => StoredText.Of(AsanaProjectLinks.LINKS.ToMentions(AsanaTaskLinks.ToMentions(text, taskIdsByGid), projectIdsByGid), markdown);
    }

    /// <summary>The ids of the Hasana tasks, trashed ones too, that the Asana tasks linked in <paramref name="texts" /> became, by Asana id.</summary>
    private async Task<Dictionary<string, long>> TaskIdsAsync(IEnumerable<string> texts, CancellationToken cancellationToken)
    {
        string[] gids = texts.SelectMany(AsanaTaskLinks.GidsIn).Distinct().ToArray();
        if (gids.Length == 0)
            return new Dictionary<string, long>();

        return (await db.Tasks.IgnoreQueryFilters().AsNoTracking().Where(task => task.AsanaGid != null && gids.Contains(task.AsanaGid)).OrderBy(task => task.Id)
                .Select(task => new { task.Id, Gid = task.AsanaGid! }).ToListAsync(cancellationToken))
            .DistinctBy(task => task.Gid).ToDictionary(task => task.Gid, task => task.Id);
    }

    /// <summary>Those of <paramref name="pairs" /> whose tasks are both out of the trash, as a Mention relates only tasks that may be read.</summary>
    private async Task<List<TaskPair>> LiveAsync(List<TaskPair> pairs, CancellationToken cancellationToken)
    {
        long[] involved = pairs.SelectMany(pair => new[] { pair.TaskId, pair.OtherId }).Distinct().ToArray();
        HashSet<long> trashed = (await db.Tasks.IgnoreQueryFilters().Where(task => involved.Contains(task.Id) && task.DeletedAt != null).Select(task => task.Id).ToListAsync(cancellationToken))
            .ToHashSet();
        return pairs.Where(pair => !trashed.Contains(pair.TaskId) && !trashed.Contains(pair.OtherId)).ToList();
    }

    /// <summary>The Mentions that <paramref name="after" /> holds and <paramref name="before" /> did not.</summary>
    private static List<MentionLink> NewMentions(string before, string after) => after.Mentions().Except(before.Mentions()).Distinct().ToList();
}
