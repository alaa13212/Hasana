using Hasana.Domain.Comments;
using Hasana.Domain.Goals;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class ImportProjectLinks(HasanaDbContext db, IImportedWork imported, IMarkdownText markdown) : IImportProjectLinks
{
    private const string LINK_MARK = AsanaTaskLinks.LINK_MARK;

    /// <summary>How many tasks, projects or goals with links are changed at once.</summary>
    private const int ITEMS_PER_PAGE = 100;

    /// <summary>The comments that may hold links.</summary>
    private IQueryable<Comment> Comments => db.Comments.IgnoreQueryFilters().Where(comment => comment.Body.Contains(LINK_MARK));

    /// <summary>The verdicts that may hold links.</summary>
    private IQueryable<ReviewVerdict> Verdicts => db.ReviewVerdicts.IgnoreQueryFilters().Where(verdict => verdict.Comment.Contains(LINK_MARK));

    /// <summary>The Status updates of projects that may hold links.</summary>
    private IQueryable<StatusUpdate> ProjectUpdates => db.StatusUpdates.IgnoreQueryFilters().Where(update => update.CurrentProgress.Contains(LINK_MARK) || update.NextSteps.Contains(LINK_MARK));

    /// <summary>The Status updates of goals that may hold links.</summary>
    private IQueryable<GoalStatusUpdate> GoalUpdates =>
        db.GoalStatusUpdates.IgnoreQueryFilters().Where(update => update.CurrentProgress.Contains(LINK_MARK) || update.NextSteps.Contains(LINK_MARK));

    public async Task LinkAsync(long loadId, CancellationToken cancellationToken)
    {
        IQueryable<long> tasks = db.Tasks.IgnoreQueryFilters()
            .Where(task => task.ImportLoadId == loadId
                           && (task.Description.Contains(LINK_MARK) || Comments.Any(comment => comment.TaskId == task.Id) || Verdicts.Any(verdict => verdict.Round.Deliverable.Review.TaskId == task.Id)))
            .Select(task => task.Id);
        await EachPageAsync(tasks, page => imported.ChangeTasksAsync(new ImportedTasks(loadId, page), () => LinkTasksAsync(page, cancellationToken), cancellationToken), cancellationToken);

        IQueryable<long> projects = db.Projects.IgnoreQueryFilters().Where(project => project.ImportLoadId == loadId && ProjectUpdates.Any(update => update.ProjectId == project.Id)).Select(project => project.Id);
        await EachPageAsync(projects, page => imported.ChangeProjectsAsync(new ImportedProjects(loadId, page), () => LinkProjectsAsync(page, cancellationToken), cancellationToken), cancellationToken);

        IQueryable<long> goals = db.Goals.IgnoreQueryFilters()
            .Where(goal => goal.ImportLoadId == loadId && (goal.Description.Contains(LINK_MARK) || GoalUpdates.Any(update => update.GoalId == goal.Id))).Select(goal => goal.Id);
        await EachPageAsync(goals, page => imported.ChangeGoalsAsync(new ImportedGoals(loadId, page), () => LinkGoalsAsync(page, cancellationToken), cancellationToken), cancellationToken);
    }

    private static async Task EachPageAsync(IQueryable<long> ids, Func<long[], Task> change, CancellationToken cancellationToken)
    {
        long after = 0;
        while (await PageAfterAsync(ids, after, cancellationToken) is { Length: > 0 } page)
        {
            await change(page);
            after = page[^1];
        }
    }

    private static Task<long[]> PageAfterAsync(IQueryable<long> ids, long after, CancellationToken cancellationToken) =>
        ids.Where(id => id > after).Order().Take(ITEMS_PER_PAGE).ToArrayAsync(cancellationToken);

    private async Task LinkTasksAsync(long[] taskIds, CancellationToken cancellationToken)
    {
        List<TaskItem> tasks = await db.Tasks.IgnoreQueryFilters().Where(task => taskIds.Contains(task.Id) && task.Description.Contains(LINK_MARK)).ToListAsync(cancellationToken);
        List<Comment> comments = await Comments.Where(comment => taskIds.Contains(comment.TaskId)).ToListAsync(cancellationToken);
        List<ReviewVerdict> verdicts = await Verdicts.Where(verdict => taskIds.Contains(verdict.Round.Deliverable.Review.TaskId)).ToListAsync(cancellationToken);
        Dictionary<string, long> projectIds = await ProjectIdsAsync([.. tasks.Select(task => task.Description), .. comments.Select(comment => comment.Body), .. verdicts.Select(verdict => verdict.Comment)], cancellationToken);
        foreach (TaskItem task in tasks)
        {
            if (Linked(task.Description, projectIds) is { } description)
                task.Describe(description);
        }

        foreach (Comment comment in comments)
        {
            if (Linked(comment.Body, projectIds) is not { } body)
                continue;

            comment.Mentions.AddRange(body.Value.Mentions().Except(comment.Body.Mentions()).Select(link => link.ToMention()));
            comment.Write(body);
        }

        foreach (ReviewVerdict verdict in verdicts)
            verdict.Comment = Linked(verdict.Comment, projectIds)?.Value ?? verdict.Comment;
    }

    private async Task LinkProjectsAsync(long[] linkingIds, CancellationToken cancellationToken) =>
        await LinkUpdatesAsync(await ProjectUpdates.Where(update => linkingIds.Contains(update.ProjectId)).ToListAsync(cancellationToken), cancellationToken);

    private async Task LinkGoalsAsync(long[] goalIds, CancellationToken cancellationToken)
    {
        List<Goal> goals = await db.Goals.IgnoreQueryFilters().Where(goal => goalIds.Contains(goal.Id) && goal.Description.Contains(LINK_MARK)).ToListAsync(cancellationToken);
        Dictionary<string, long> projectIds = await ProjectIdsAsync(goals.Select(goal => goal.Description), cancellationToken);
        foreach (Goal goal in goals)
        {
            if (Linked(goal.Description, projectIds) is { } description)
                goal.Describe(description);
        }

        await LinkUpdatesAsync(await GoalUpdates.Where(update => goalIds.Contains(update.GoalId)).ToListAsync(cancellationToken), cancellationToken);
    }

    private async Task LinkUpdatesAsync<TValue>(IReadOnlyList<StatusUpdateBase<TValue>> updates, CancellationToken cancellationToken) where TValue : struct, Enum
    {
        Dictionary<string, long> projectIds = await ProjectIdsAsync(updates.SelectMany(update => new[] { update.CurrentProgress, update.NextSteps }), cancellationToken);
        foreach (StatusUpdateBase<TValue> update in updates)
        {
            update.CurrentProgress = Linked(update.CurrentProgress, projectIds)?.Value ?? update.CurrentProgress;
            update.NextSteps = Linked(update.NextSteps, projectIds)?.Value ?? update.NextSteps;
        }
    }

    /// <summary><paramref name="text" /> with its links to the projects among <paramref name="projectIds" />, by Asana id, as Mentions; null when it has none.</summary>
    private StoredText? Linked(string text, Dictionary<string, long> projectIds)
    {
        string linked = AsanaProjectLinks.LINKS.ToMentions(text, projectIds);
        return linked == text ? null : StoredText.Of(linked, markdown);
    }

    /// <summary>The ids of the Hasana projects, trashed ones too, that the Asana projects linked in <paramref name="texts" /> became, by Asana id.</summary>
    private async Task<Dictionary<string, long>> ProjectIdsAsync(IEnumerable<string> texts, CancellationToken cancellationToken)
    {
        string[] gids = texts.SelectMany(AsanaProjectLinks.LINKS.GidsIn).Distinct().ToArray();
        return (await db.Projects.IgnoreQueryFilters().AsNoTracking().Where(project => project.AsanaGid != null && gids.Contains(project.AsanaGid)).OrderBy(project => project.Id)
                .Select(project => new { project.Id, Gid = project.AsanaGid! }).ToListAsync(cancellationToken))
            .DistinctBy(project => project.Gid).ToDictionary(project => project.Gid, project => project.Id);
    }
}
