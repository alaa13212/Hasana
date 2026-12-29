using Hasana.Domain.Comments;
using Hasana.Domain.Goals;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Search;
using Hasana.Domain.TaskTemplates;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class ImportProjectLinks(HasanaDbContext db, IImportedWork imported, IMarkdownText markdown) : IImportProjectLinks
{
    private const string LINK_MARK = AsanaLinks.LINK_MARK;

    /// <summary>How many tasks, projects or goals with links are changed at once.</summary>
    private const int ITEMS_PER_PAGE = 100;

    /// <summary>The <see cref="Goal.DescriptionVersion" /> of a goal, a project or a task of a Task template, whose description is still the one its load wrote.</summary>
    private const int IMPORTED_DESCRIPTION_VERSION = 1;

    /// <summary>The Status updates of projects that an import wrote, nobody changed since and may hold links.</summary>
    private IQueryable<StatusUpdate> ProjectUpdates => db.StatusUpdates.IgnoreQueryFilters()
        .Where(update => update.IsImported && !update.IsEdited && (update.CurrentProgress.Contains(LINK_MARK) || update.NextSteps.Contains(LINK_MARK)));

    /// <summary>The Status updates of goals that an import wrote, nobody changed since and may hold links.</summary>
    private IQueryable<GoalStatusUpdate> GoalUpdates => db.GoalStatusUpdates.IgnoreQueryFilters()
        .Where(update => update.IsImported && !update.IsEdited && (update.CurrentProgress.Contains(LINK_MARK) || update.NextSteps.Contains(LINK_MARK)));

    /// <summary>The projects whose Project description an import wrote, nobody changed since and may hold links.</summary>
    private IQueryable<Project> DescribedProjects => db.Projects.IgnoreQueryFilters().Where(project => project.DescriptionVersion == IMPORTED_DESCRIPTION_VERSION && project.Description.Contains(LINK_MARK));

    /// <summary>The goals whose description an import wrote, nobody changed since and may hold links.</summary>
    private IQueryable<Goal> DescribedGoals => db.Goals.IgnoreQueryFilters().Where(goal => goal.DescriptionVersion == IMPORTED_DESCRIPTION_VERSION && goal.Description.Contains(LINK_MARK));

    /// <summary>The tasks of Task templates whose description an import wrote, nobody changed since and may hold links.</summary>
    private IQueryable<TaskTemplateTask> TemplateTasks => db.TaskTemplateTasks.IgnoreQueryFilters()
        .Where(task => task.TaskTemplate.ImportLoadId != null && task.DescriptionVersion == IMPORTED_DESCRIPTION_VERSION && task.Description.Contains(LINK_MARK));

    public async Task LinkAsync(long loadId, CancellationToken cancellationToken)
    {
        IQueryable<ReviewVerdict> verdicts = VerdictsOf(loadId);
        IQueryable<long> tasks = db.Tasks.IgnoreQueryFilters()
            .Where(task => task.ImportLoadId == loadId && verdicts.Any(verdict => verdict.Round.Deliverable.Review.TaskId == task.Id)).Select(task => task.Id);
        await EachPageAsync(tasks, page => imported.ChangeTasksAsync(new ImportedTasks(loadId, page), () => LinkVerdictsAsync(new ImportedTasks(loadId, page), cancellationToken), cancellationToken), cancellationToken);

        IQueryable<long> projects = db.Projects.IgnoreQueryFilters()
            .Where(project => project.ImportLoadId == loadId && (DescribedProjects.Any(described => described.Id == project.Id) || ProjectUpdates.Any(update => update.ProjectId == project.Id) || TemplateTasks.Any(task => task.TaskTemplate.ProjectId == project.Id))).Select(project => project.Id);
        await EachPageAsync(projects, page => imported.ChangeProjectsAsync(new ImportedProjects(loadId, page), () => LinkProjectsAsync(page, cancellationToken), cancellationToken), cancellationToken);

        IQueryable<long> goals = db.Goals.IgnoreQueryFilters()
            .Where(goal => goal.ImportLoadId == loadId && (DescribedGoals.Any(described => described.Id == goal.Id) || GoalUpdates.Any(update => update.GoalId == goal.Id))).Select(goal => goal.Id);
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

    /// <summary>The verdicts on any task that were given before the load with the id <paramref name="loadId" /> started and may hold links, which takes in those it brought in.</summary>
    private IQueryable<ReviewVerdict> VerdictsOf(long loadId) => db.ReviewVerdicts.IgnoreQueryFilters()
        .Where(verdict => verdict.Comment.Contains(LINK_MARK) && db.ImportLoads.Any(load => load.Id == loadId && verdict.At < load.StartedAt));

    private async Task LinkVerdictsAsync(ImportedTasks tasks, CancellationToken cancellationToken)
    {
        long[] taskIds = tasks.TaskIds;
        List<ReviewVerdict> verdicts = await VerdictsOf(tasks.LoadId).Where(verdict => taskIds.Contains(verdict.Round.Deliverable.Review.TaskId)).ToListAsync(cancellationToken);
        Dictionary<string, long> projectIds = await db.ReadAsanaProjectIdsAsync(verdicts.Select(verdict => verdict.Comment), cancellationToken);
        foreach (ReviewVerdict verdict in verdicts)
            verdict.Comment = Linked(verdict.Comment, projectIds)?.Value ?? verdict.Comment;
    }

    private async Task LinkProjectsAsync(long[] projectIds, CancellationToken cancellationToken)
    {
        await LinkDescriptionsAsync(await DescribedProjects.Where(project => projectIds.Contains(project.Id)).ToListAsync(cancellationToken), cancellationToken);
        await LinkUpdatesAsync(await ProjectUpdates.Where(update => projectIds.Contains(update.ProjectId)).ToListAsync(cancellationToken), cancellationToken);
        await LinkDescriptionsAsync(await TemplateTasks.Where(task => projectIds.Contains(task.TaskTemplate.ProjectId!.Value)).ToListAsync(cancellationToken), cancellationToken);
    }

    private async Task LinkGoalsAsync(long[] goalIds, CancellationToken cancellationToken)
    {
        await LinkDescriptionsAsync(await DescribedGoals.Where(goal => goalIds.Contains(goal.Id)).ToListAsync(cancellationToken), cancellationToken);
        await LinkUpdatesAsync(await GoalUpdates.Where(update => goalIds.Contains(update.GoalId)).ToListAsync(cancellationToken), cancellationToken);
    }

    private async Task LinkDescriptionsAsync(IReadOnlyList<IDescribed> items, CancellationToken cancellationToken)
    {
        Dictionary<string, long> projectIds = await db.ReadAsanaProjectIdsAsync(items.Select(item => item.Description), cancellationToken);
        foreach (IDescribed item in items)
        {
            if (Linked(item.Description, projectIds) is { } description)
                item.Describe(description);
        }
    }

    private async Task LinkUpdatesAsync<TValue>(IReadOnlyList<StatusUpdateBase<TValue>> updates, CancellationToken cancellationToken) where TValue : struct, Enum
    {
        Dictionary<string, long> projectIds = await db.ReadAsanaProjectIdsAsync(updates.SelectMany(update => new[] { update.CurrentProgress, update.NextSteps }), cancellationToken);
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
}
