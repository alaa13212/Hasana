using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskHomeService(HasanaDbContext db, ITaskAccess tasks, IProjectAccess access) : ITaskHomeService
{
    public async Task AddHomeAsync(AddHomeForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        TaskItem task = await tasks.FindInProjectsAsync(form.TaskId, cancellationToken);
        long projectId = form.ProjectId!.Value;
        await access.RequireWorkOnProjectAsync(projectId, cancellationToken);
        await RequireSectionAsync(projectId, form.SectionId, cancellationToken);
        if (await db.TaskHomes.AnyAsync(home => home.TaskId == task.Id && home.ProjectId == projectId, cancellationToken))
            return;

        int last = await db.TaskHomes.Where(home => home.ProjectId == projectId && home.SectionId == form.SectionId)
            .MaxAsync(home => (int?)home.Position, cancellationToken) ?? 0;
        db.TaskHomes.Add(new TaskHome { TaskId = task.Id, ProjectId = projectId, SectionId = form.SectionId, Position = last + 1 });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveHomeAsync(RemoveHomeForm form, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.FindInProjectsAsync(form.TaskId, cancellationToken);
        await access.RequireWorkOnProjectAsync(form.ProjectId, cancellationToken);
        List<TaskHome> homes = await db.TaskHomes.Where(home => home.TaskId == task.Id).OrderBy(home => home.ProjectId).ToListAsync(cancellationToken);
        TaskHome leaving = homes.SingleOrDefault(home => home.ProjectId == form.ProjectId) ?? throw new RefusedException(Refusal.TaskNotInProject);
        if (homes.Count == 1)
            throw new RefusedException(Refusal.TaskNeedsAHome);

        homes.Remove(leaving);
        db.TaskHomes.Remove(leaving);
        if (task.ProjectId == leaving.ProjectId)
            await HandOverAsync(task, homes[0].ProjectId, cancellationToken);

        await NumberSectionAsync(new SectionKey(leaving.ProjectId, leaving.SectionId), leaving, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task MoveTaskAsync(MoveTaskForm form, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.FindInProjectsAsync(form.TaskId, cancellationToken);
        await access.RequireWorkOnProjectAsync(form.ProjectId, cancellationToken);
        await RequireSectionAsync(form.ProjectId, form.SectionId, cancellationToken);
        TaskHome home = await db.TaskHomes.SingleOrDefaultAsync(item => item.TaskId == task.Id && item.ProjectId == form.ProjectId, cancellationToken)
                        ?? throw new RefusedException(Refusal.TaskNotInProject);
        long? from = home.SectionId;
        List<TaskHome> target = await SectionHomesAsync(new SectionKey(form.ProjectId, form.SectionId), home, cancellationToken);
        target.Insert(Math.Clamp(form.Position - 1, 0, target.Count), home);
        home.SectionId = form.SectionId;
        TaskHome.Number(target);
        if (from != form.SectionId)
            await NumberSectionAsync(new SectionKey(form.ProjectId, from), home, cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Makes <paramref name="projectId" /> the project that owns <paramref name="task" />.</summary>
    private async Task HandOverAsync(TaskItem task, long projectId, CancellationToken cancellationToken)
    {
        await db.Tasks.Where(item => item.Id == task.Id || item.ParentId == task.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.ProjectId, projectId), cancellationToken);
        task.ProjectId = projectId;
    }

    /// <summary>The homes of a section other than <paramref name="except" />, in order.</summary>
    private async Task<List<TaskHome>> SectionHomesAsync(SectionKey section, TaskHome except, CancellationToken cancellationToken) =>
        await db.TaskHomes.Where(home => home.ProjectId == section.ProjectId && home.SectionId == section.SectionId && home.TaskId != except.TaskId)
            .OrderBy(home => home.Position).ThenBy(home => home.TaskId).ToListAsync(cancellationToken);

    /// <summary>Closes the gap a home left in its section, without counting <paramref name="left" />.</summary>
    private async Task NumberSectionAsync(SectionKey section, TaskHome left, CancellationToken cancellationToken) =>
        TaskHome.Number(await SectionHomesAsync(section, left, cancellationToken));

    private async Task RequireSectionAsync(long projectId, long? sectionId, CancellationToken cancellationToken)
    {
        if (sectionId is { } id && !await db.Sections.AnyAsync(section => section.Id == id && section.ProjectId == projectId, cancellationToken))
            throw new RefusedException(Refusal.UnknownSection);
    }

    /// <summary>A project's section, or the tasks in no section when <see cref="SectionId" /> is null.</summary>
    private readonly record struct SectionKey(long ProjectId, long? SectionId);
}
