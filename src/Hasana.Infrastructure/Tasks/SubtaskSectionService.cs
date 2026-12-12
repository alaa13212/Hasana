using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class SubtaskSectionService(HasanaDbContext db, ITaskAccess tasks, IActivityLog activity) : ISubtaskSectionService
{
    public async Task<long> AddSectionAsync(NewSubtaskSectionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        TaskItem task = await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
        int last = await db.SubtaskSections.Where(section => section.TaskId == task.Id).MaxAsync(section => (int?)section.Position, cancellationToken) ?? 0;
        SubtaskSection added = new() { TaskId = task.Id, Name = form.Name.Trim(), Position = last + 1 };
        db.SubtaskSections.Add(added);
        activity.Record(task, new ActivityChange(ActivityKind.SubtaskSectionAdded, To: added.Name));
        await db.SaveChangesAsync(cancellationToken);
        return added.Id;
    }

    public async Task RenameSectionAsync(RenameSectionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await db.ChangeResolvingConflictsAsync(async () =>
        {
            (TaskItem task, List<SubtaskSection> sections) = await FindForChangeAsync(form.OwnerId, cancellationToken);
            SubtaskSection section = sections.Require(form.SectionId);
            string name = form.Name.Trim();
            if (name == section.Name)
                return;

            activity.Record(task, new ActivityChange(ActivityKind.SubtaskSectionRenamed, section.Name, name));
            section.Name = name;
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public async Task MoveSectionAsync(MoveSectionForm form, CancellationToken cancellationToken) =>
        await db.ChangeResolvingConflictsAsync(async () =>
        {
            (TaskItem task, List<SubtaskSection> sections) = await FindForChangeAsync(form.OwnerId, cancellationToken);
            SubtaskSection section = sections.Require(form.SectionId);
            if (sections.Move(section, form.Places))
                activity.Record(task, new ActivityChange(ActivityKind.SubtaskSectionMoved, To: section.Name));

            await db.SaveChangesAsync(cancellationToken);
        });

    public async Task RemoveSectionAsync(RemoveSectionForm form, CancellationToken cancellationToken) =>
        await db.ChangeResolvingConflictsAsync(async () =>
        {
            (TaskItem task, List<SubtaskSection> sections) = await FindForChangeAsync(form.OwnerId, cancellationToken);
            SubtaskSection section = sections.Require(form.SectionId);
            List<TaskItem> subtasks = await db.Tasks.Where(item => item.ParentId == task.Id && (item.SectionId == section.Id || item.SectionId == null))
                .OrderBy(item => item.Position).ThenBy(item => item.Id).ToListAsync(cancellationToken);
            List<TaskItem> loose = subtasks.Where(item => item.SectionId is null).ToList();
            subtasks.Where(item => item.SectionId is not null).ToList().MoveToNoSection(loose);
            db.SubtaskSections.Remove(section);
            activity.Record(task, new ActivityChange(ActivityKind.SubtaskSectionRemoved, From: section.Name));
            await db.SaveChangesAsync(cancellationToken);
        });

    /// <summary>The task with <paramref name="taskId" />, which the caller may change, and its sections in order, tracked.</summary>
    private async Task<(TaskItem Task, List<SubtaskSection> Sections)> FindForChangeAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.FindForChangeAsync(taskId, cancellationToken);
        List<SubtaskSection> sections = await db.SubtaskSections.Where(section => section.TaskId == task.Id)
            .OrderBy(section => section.Position).ThenBy(section => section.Id).ToListAsync(cancellationToken);
        return (task, sections);
    }
}
