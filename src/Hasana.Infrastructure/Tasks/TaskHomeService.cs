using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Positions;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskHomeService(HasanaDbContext db, IWorkChanges changes, IProjectAccess access, IActivityLog activity, IVisibility visibility) : ITaskHomeService
{
    public async Task AddHomeAsync(AddHomeForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long projectId = form.ProjectId!.Value;
        await changes.ChangeTaskHomeAsync(new HomeKey(form.TaskId, projectId), async task =>
        {
            ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
            if (!await db.Tasks.Where(scope.TasksThroughProjects).AnyAsync(item => item.Id == task.Id, cancellationToken))
                throw new RefusedException(Refusal.ProjectChangeNotAllowed);

            await access.RequireWorkOnProjectAsync(projectId, cancellationToken);
            await RequireSectionAsync(projectId, form.SectionId, cancellationToken);
            if (await db.HomesOf(task.Id).AnyAsync(home => home.ProjectId == projectId, cancellationToken))
                return;

            int position = await TaskPositions.NextInSectionAsync(db.TaskHomes, new SectionKey(projectId, form.SectionId), cancellationToken);
            db.TaskHomes.Add(new TaskHome { TaskId = task.Id, ProjectId = projectId, SectionId = form.SectionId, Position = position });
            activity.Record(task, new ActivityChange(ActivityKind.HomeAdded, To: await ProjectNameAsync(projectId, cancellationToken), TargetId: projectId));
        }, cancellationToken);
    }

    public async Task RemoveHomeAsync(RemoveHomeForm form, CancellationToken cancellationToken) =>
        await changes.ChangeTaskHomeAsync(new HomeKey(form.TaskId, form.ProjectId), async task =>
        {
            await access.RequireWorkOnProjectAsync(form.ProjectId, cancellationToken);
            List<TaskHome> homes = await db.TaskHomes.Where(home => home.TaskId == task.Id).OrderBy(home => home.ProjectId).ToListAsync(cancellationToken);
            TaskHome leaving = homes.SingleOrDefault(home => home.ProjectId == form.ProjectId) ?? throw new RefusedException(Refusal.TaskNotInProject);
            if (task.ParentId is null && homes.Count == 1)
                throw new RefusedException(Refusal.TaskNeedsAHome);

            homes.Remove(leaving);
            db.TaskHomes.Remove(leaving);
            activity.Record(task, new ActivityChange(ActivityKind.HomeRemoved, From: await ProjectNameAsync(form.ProjectId, cancellationToken), TargetId: form.ProjectId));
            if (task.ParentId is null && task.ProjectId == leaving.ProjectId)
                await HandOverAsync(task, homes[0].ProjectId, cancellationToken);

            await NumberSectionAsync(new SectionKey(leaving.ProjectId, leaving.SectionId), leaving, cancellationToken);
        }, cancellationToken);

    public async Task MoveTaskAsync(MoveTaskForm form, CancellationToken cancellationToken) =>
        await changes.ChangeTaskHomeAsync(new HomeKey(form.TaskId, form.ProjectId), async task =>
        {
            await access.RequireWorkOnProjectAsync(form.ProjectId, cancellationToken);
            await RequireSectionAsync(form.ProjectId, form.SectionId, cancellationToken);
            TaskHome home = await db.TaskHomes.SingleOrDefaultAsync(item => item.TaskId == task.Id && item.ProjectId == form.ProjectId, cancellationToken)
                            ?? throw new RefusedException(Refusal.TaskNotInProject);
            long? from = home.SectionId;
            int fromPosition = home.Position;
            List<TaskHome> target = await SectionHomesAsync(new SectionKey(form.ProjectId, form.SectionId), home, cancellationToken);
            int unnamedPlace = from == form.SectionId ? target.Count(other => other.Position < fromPosition) : target.Count;
            target.Insert(target.PlaceFor(form, new NeighbourLookup<TaskHome>(other => other.TaskId, unnamedPlace)), home);
            home.SectionId = form.SectionId;
            PositionedList.Number(target);
            if (from != form.SectionId)
                await NumberSectionAsync(new SectionKey(form.ProjectId, from), home, cancellationToken);

            if (from != form.SectionId || fromPosition != home.Position)
                await RecordMoveAsync(task, home, cancellationToken);
        }, cancellationToken);

    private async Task RecordMoveAsync(TaskItem task, TaskHome home, CancellationToken cancellationToken)
    {
        string? section = home.SectionId is { } sectionId
            ? await db.Sections.Where(item => item.Id == sectionId).Select(item => item.Name).SingleOrDefaultAsync(cancellationToken)
              ?? throw new RefusedException(Refusal.UnknownSection)
            : null;
        activity.Record(task, new ActivityChange(ActivityKind.HomeMoved, From: await ProjectNameAsync(home.ProjectId, cancellationToken), To: section, TargetId: home.ProjectId));
    }

    private async Task<string> ProjectNameAsync(long projectId, CancellationToken cancellationToken) =>
        await db.Projects.Where(project => project.Id == projectId).Select(project => project.Name).SingleAsync(cancellationToken);

    /// <summary>Makes <paramref name="projectId" /> the project that owns <paramref name="task" /> and its subtasks at any depth.</summary>
    private async Task HandOverAsync(TaskItem task, long projectId, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> affected = db.Tasks.Where(item => item.Id == task.Id || item.Ancestors.Any(above => above.AncestorId == task.Id));
        long[] affectedIds = await affected.Select(item => item.Id).ToArrayAsync(cancellationToken);
        LiveItem[] reaches =
        [
            new LiveItem(LiveItemKind.Project, task.ProjectId),
            new LiveItem(LiveItemKind.Project, projectId),
            .. affectedIds.Select(id => new LiveItem(LiveItemKind.Task, id)),
        ];
        await changes.UpdateInBulkAsync(new BulkUpdate<TaskItem>(affected, setters => setters.SetProperty(item => item.ProjectId, projectId), reaches), cancellationToken);
        task.ProjectId = projectId;
    }

    /// <summary>The homes of a section other than <paramref name="except" />, in order.</summary>
    private async Task<List<TaskHome>> SectionHomesAsync(SectionKey section, TaskHome except, CancellationToken cancellationToken) =>
        await db.TaskHomes.Where(home => home.ProjectId == section.ProjectId && home.SectionId == section.SectionId && home.TaskId != except.TaskId)
            .OrderBy(home => home.Position).ThenBy(home => home.TaskId).ToListAsync(cancellationToken);

    /// <summary>Closes the gap a home left in its section, without counting <paramref name="left" />.</summary>
    private async Task NumberSectionAsync(SectionKey section, TaskHome left, CancellationToken cancellationToken) =>
        PositionedList.Number(await SectionHomesAsync(section, left, cancellationToken));

    private async Task RequireSectionAsync(long projectId, long? sectionId, CancellationToken cancellationToken)
    {
        if (sectionId is { } id && !await db.Sections.AnyAsync(section => section.Id == id && section.ProjectId == projectId, cancellationToken))
            throw new RefusedException(Refusal.UnknownSection);
    }
}
