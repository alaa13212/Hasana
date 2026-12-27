using Hasana.Application.Calendar;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.TaskTemplates;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.TaskTemplates;

internal sealed class TaskCopyService(
    HasanaDbContext db,
    IWorkChanges changes,
    ITaskAccess tasks,
    IProjectAccess projects,
    ITasksAsTemplates tasksAsTemplates,
    ITemplateTasks templateTasks,
    INewTaskMentions mentions,
    IWorkingCalendarService calendars,
    TimeProvider clock) : ITaskCopyService
{
    public async Task<long> DuplicateAsync(DuplicateTaskForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        TaskItem found = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
        long[] listingIds = await db.TaskHomes.Where(home => TreeOf(form.TaskId).Any(task => task.Id == home.TaskId)).Select(home => home.ProjectId).Distinct().ToArrayAsync(cancellationToken);
        long[] projectIds = [.. listingIds.Append(found.ProjectId).Distinct()];
        IReadOnlyList<long> made = [];
        await changes.ChangeTogetherAsync(async () =>
        {
            await changes.ChangeOnProjectsAsync(projectIds, async () =>
            {
                if (found.ParentId is { } parentId)
                    await changes.ChangeTaskUnderParentsAsync(parentId, async parent => made = await CopyUnderAsync(parent, form, cancellationToken), cancellationToken);
                else
                    made = await CopyInProjectAsync(form, projectIds, cancellationToken);
            }, cancellationToken);
            await mentions.SettleAsync(made, cancellationToken);
        }, cancellationToken);
        return made[0];
    }

    /// <summary>Makes the copy of a task of a project right after it in its section, while the projects with <paramref name="heldIds" /> are held; answers the ids of the tasks made.</summary>
    private async Task<IReadOnlyList<long>> CopyInProjectAsync(DuplicateTaskForm form, IReadOnlyCollection<long> heldIds, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
        TaskHome? home = await db.HomesOf(task.Id).AsNoTracking().SingleOrDefaultAsync(item => item.ProjectId == task.ProjectId, cancellationToken);
        if (home is null || !heldIds.Contains(task.ProjectId))
            throw new RefusedException(Refusal.TaskChangedMeanwhile);

        IReadOnlyList<long> made = await MakeAsync(task, new TemplateUse(form.Name.Trim(), home.SectionId), cancellationToken);
        long copyId = made[0];
        IQueryable<TaskHome> below = db.TaskHomes.IgnoreQueryFilters()
            .Where(other => other.ProjectId == home.ProjectId && other.SectionId == home.SectionId && other.Position > home.Position && other.TaskId != copyId);
        await changes.UpdateInBulkAsync(new BulkUpdate<TaskHome>(below, setters => setters.SetProperty(other => other.Position, other => other.Position + 1), [new LiveItem(LiveItemKind.Project, home.ProjectId)]), cancellationToken);
        (await db.TaskHomes.SingleAsync(item => item.TaskId == copyId && item.ProjectId == home.ProjectId, cancellationToken)).Position = home.Position + 1;
        return made;
    }

    /// <summary>Makes the copy of a subtask of <paramref name="parent" /> right after it; answers the ids of the tasks made.</summary>
    private async Task<IReadOnlyList<long>> CopyUnderAsync(TaskItem parent, DuplicateTaskForm form, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
        if (task.ParentId != parent.Id)
            throw new RefusedException(Refusal.TaskChangedMeanwhile);

        await db.Entry(parent).Collection(item => item.Homes).LoadAsync(cancellationToken);
        await db.Entry(parent).Collection(item => item.Ancestors).Query().Include(above => above.Ancestor.Homes).LoadAsync(cancellationToken);
        IQueryable<TaskItem> below = db.Tasks.IgnoreQueryFilters().Where(other => other.ParentId == parent.Id && other.SectionId == task.SectionId && other.Position > task.Position);
        await changes.UpdateInBulkAsync(new BulkUpdate<TaskItem>(below, setters => setters.SetProperty(other => other.Position, other => other.Position + 1), [new LiveItem(LiveItemKind.Task, parent.Id)]), cancellationToken);
        return await MakeAsync(task, new TemplateUse(form.Name.Trim(), task.SectionId) { Under = new SubtaskPlace(parent, task.Position + 1) }, cancellationToken);
    }

    /// <summary>Makes a copy of <paramref name="task" /> and its subtasks where <paramref name="use" /> says; answers their ids, the task's first.</summary>
    private async Task<IReadOnlyList<long>> MakeAsync(TaskItem task, TemplateUse use, CancellationToken cancellationToken)
    {
        Project project = await projects.RequireWorkOnProjectAsync(task.ProjectId, cancellationToken);
        if (await TreeOf(task.Id).CountAsync(cancellationToken) > TaskTemplate.MAX_SUBTASKS + 1)
            throw new RefusedException(Refusal.TooManySubtasksToDuplicate);

        TaskTemplate original = await tasksAsTemplates.ReadAsync(task, project.Id, cancellationToken);
        original.Project = project;
        foreach (TaskTemplateTask held in original.Tasks)
        {
            held.Repeat = null;
            held.Followers.Clear();
        }

        NameProjectsAbove(original.Tasks[0], use.Under);
        DateOnly today = (await calendars.ReadCalendarAsync(clock, cancellationToken)).Today;
        Dictionary<long, TaskDays> days = await TreeOf(task.Id).Select(item => new { item.Id, item.StartDate, item.DueDate, item.RequestedDate, IsForAnotherTeam = item.AssigneeTeamId != null && item.AssigneeTeamId != item.Project.TeamId })
            .ToDictionaryAsync(item => item.Id, item => new TaskDays(item.StartDate, item.DueDate ?? (item.IsForAnotherTeam ? item.RequestedDate : null)).From(today), cancellationToken);
        IReadOnlyList<long> made = (await templateTasks.MakeAsync(original, use with { Days = days }, cancellationToken)).TaskIds;
        await CopySectionsAsync(original.Tasks.Select(held => held.Id).Zip(made).ToDictionary(pair => pair.First, pair => pair.Second), cancellationToken);
        return made;
    }

    /// <summary>Has <paramref name="copy" /> name the projects it is in through the tasks above it, whose custom fields and tags it so keeps.</summary>
    private static void NameProjectsAbove(TaskTemplateTask copy, SubtaskPlace? under)
    {
        if (under is not { Parent: var parent })
            return;

        IEnumerable<long> aboveIds = parent.Ancestors.SelectMany(above => above.Ancestor.Homes).Concat(parent.Homes).Select(home => home.ProjectId).Distinct();
        copy.Projects.AddRange(aboveIds.Except(copy.Projects.Select(listing => listing.ProjectId).Append(parent.ProjectId)).Select(projectId => new TemplateTaskProject { ProjectId = projectId }).ToList());
    }

    /// <summary>Gives each copy, by the id of its original in <paramref name="copyIds" />, the subtask sections of that, with the copies of their subtasks in them.</summary>
    private async Task CopySectionsAsync(IReadOnlyDictionary<long, long> copyIds, CancellationToken cancellationToken)
    {
        long[] originalIds = [.. copyIds.Keys];
        List<SubtaskSection> sections = await db.SubtaskSections.AsNoTracking().Where(section => originalIds.Contains(section.TaskId)).ToListAsync(cancellationToken);
        if (sections.Count == 0)
            return;

        Dictionary<long, SubtaskSection> copies = sections.ToDictionary(section => section.Id, section => new SubtaskSection { TaskId = copyIds[section.TaskId], Name = section.Name, Position = section.Position });
        db.SubtaskSections.AddRange(copies.Values);
        long[] sectionIds = [.. copies.Keys];
        long[] madeIds = [.. copyIds.Values];
        Dictionary<long, TaskItem> made = await db.Tasks.Where(task => madeIds.Contains(task.Id)).ToDictionaryAsync(task => task.Id, cancellationToken);
        foreach (var placed in await db.Tasks.Where(task => originalIds.Contains(task.Id) && task.SectionId != null && sectionIds.Contains(task.SectionId.Value)).Select(task => new { task.Id, task.SectionId }).ToListAsync(cancellationToken))
            made[copyIds[placed.Id]].Section = copies[placed.SectionId!.Value];
    }

    /// <summary>The task with <paramref name="taskId" /> and every subtask below it.</summary>
    private IQueryable<TaskItem> TreeOf(long taskId) => db.Tasks.Where(task => task.Id == taskId || task.Ancestors.Any(above => above.AncestorId == taskId));
}
