using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Sections;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskHomeService(HasanaDbContext db, IWorkChanges changes, IProjectAccess access, IActivityLog activity, IVisibility visibility, ITaskOwnership ownership, ISharedReads reads)
    : ITaskHomeService, ITaskHomeMoves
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
            OrderedSections<Section, TaskHome> sections = db.SectionsOfProject(projectId);
            await RequireSectionAsync(sections, form.SectionId, cancellationToken);
            if (await db.HomesOf(task.Id).AnyAsync(home => home.ProjectId == projectId, cancellationToken))
                return;

            int position = await sections.NextPlaceAsync(form.SectionId, cancellationToken);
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

            await db.SectionsOfProject(leaving.ProjectId).CloseGapAsync(leaving, cancellationToken);
        }, cancellationToken);

    public async Task MoveTaskAsync(MoveTaskForm form, CancellationToken cancellationToken) =>
        await changes.ChangeTaskHomeAsync(new HomeKey(form.TaskId, form.ProjectId), async task =>
        {
            await access.RequireWorkOnProjectAsync(form.ProjectId, cancellationToken);
            await MoveTogetherAsync(new TaskHomesMove(form.ProjectId, [task.Id], form), cancellationToken);
        }, cancellationToken);

    public async Task MoveTogetherAsync(TaskHomesMove move, CancellationToken cancellationToken)
    {
        (long projectId, IReadOnlyList<long> taskIds, INeighbourMove place) = move;
        if (taskIds.Count == 0)
            return;

        Dictionary<long, TaskHome> homes = await db.TaskHomes.Include(home => home.Task).ThenInclude(task => task.Project)
            .Where(home => home.ProjectId == projectId && taskIds.Contains(home.TaskId)).ToDictionaryAsync(home => home.TaskId, cancellationToken);
        if (homes.Count < taskIds.Count)
            throw new RefusedException(Refusal.TaskNotInProject);

        IReadOnlyList<TaskHome> moved = await db.SectionsOfProject(projectId).MoveTogetherAsync(taskIds.Select(id => homes[id]).ToList(), place, cancellationToken);
        if (moved.Count == 0)
            return;

        string? section = place.SectionId is { } sectionId
            ? await db.Sections.Where(item => item.Id == sectionId).Select(item => item.Name).SingleOrDefaultAsync(cancellationToken)
              ?? throw new RefusedException(Refusal.UnknownSection)
            : null;
        string project = await ProjectNameAsync(projectId, cancellationToken);
        foreach (TaskHome home in moved)
            activity.Record(home.Task, new ActivityChange(ActivityKind.HomeMoved, From: project, To: section, TargetId: projectId));
    }

    /// <summary>Refuses with <see cref="Refusal.UnknownSection" /> unless <paramref name="sectionId" /> is no section or one of <paramref name="sections" />.</summary>
    private Task RequireSectionAsync(OrderedSections<Section, TaskHome> sections, long? sectionId, CancellationToken cancellationToken) =>
        reads.OnceAsync((nameof(Section), sectionId), async () =>
        {
            await sections.RequireAsync(sectionId, cancellationToken);
            return true;
        });

    private Task<string> ProjectNameAsync(long projectId, CancellationToken cancellationToken) =>
        reads.OnceAsync((nameof(Project), projectId), () => db.Projects.Where(project => project.Id == projectId).Select(project => project.Name).SingleAsync(cancellationToken));

    /// <summary>
    ///     Makes <paramref name="projectId" /> the project that owns <paramref name="task" /> and its subtasks at any depth, deleted ones too; refuses with
    ///     <see cref="Refusal.MilestoneNeedsDeliveryProject" /> a Backlog that would come to own a Milestone among them.
    /// </summary>
    private async Task HandOverAsync(TaskItem task, long projectId, CancellationToken cancellationToken)
    {
        bool isToBacklog = await db.Projects.AnyAsync(project => project.Id == projectId && project.Kind == ProjectKind.Backlog, cancellationToken);
        if (isToBacklog && await db.Tasks.IgnoreQueryFilters().AnyAsync(item => item.IsMilestone && (item.Id == task.Id || item.Ancestors.Any(above => above.AncestorId == task.Id)), cancellationToken))
            throw new RefusedException(Refusal.MilestoneNeedsDeliveryProject);

        await ownership.HandOverAsync(new HandOver(task.ProjectId, projectId, [task.Id]), cancellationToken);
        task.ProjectId = projectId;
    }
}
