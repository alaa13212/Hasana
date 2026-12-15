using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class SubtaskSectionService(HasanaDbContext db, IWorkChanges changes, IActivityLog activity) : ISubtaskSectionService
{
    public async Task<long> AddSectionAsync(NewSubtaskSectionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        SubtaskSection? added = null;
        await changes.ChangeTaskAsync(form.TaskId, async task =>
        {
            int place = await db.SubtaskSections.Where(section => section.TaskId == task.Id).NextPlaceAsync(cancellationToken);
            added = new() { TaskId = task.Id, Name = form.Name.Trim(), Position = place };
            db.SubtaskSections.Add(added);
            activity.Record(task, new ActivityChange(ActivityKind.SubtaskSectionAdded, To: added.Name));
        }, cancellationToken);
        return added!.Id;
    }

    public async Task RenameSectionAsync(RenameSectionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTaskAsync(form.OwnerId, async task =>
        {
            SubtaskSection section = (await ReadSectionsAsync(task.Id, cancellationToken)).Require(form.SectionId);
            string previous = section.Name;
            if (section.Rename(form.Name))
                activity.Record(task, new ActivityChange(ActivityKind.SubtaskSectionRenamed, previous, section.Name));
        }, cancellationToken);
    }

    public async Task MoveSectionAsync(MoveSectionForm form, CancellationToken cancellationToken) =>
        await changes.ChangeTaskAsync(form.OwnerId, async task =>
        {
            List<SubtaskSection> sections = await ReadSectionsAsync(task.Id, cancellationToken);
            SubtaskSection section = sections.Require(form.SectionId);
            if (sections.Move(section, form.Places))
                activity.Record(task, new ActivityChange(ActivityKind.SubtaskSectionMoved, To: section.Name));
        }, cancellationToken);

    public async Task RemoveSectionAsync(RemoveSectionForm form, CancellationToken cancellationToken) =>
        await changes.ChangeTaskAsync(form.OwnerId, async task =>
        {
            List<SubtaskSection> sections = await ReadSectionsAsync(task.Id, cancellationToken);
            SubtaskSection section = sections.Require(form.SectionId);
            List<TaskItem> subtasks = await db.Tasks.Where(item => item.ParentId == task.Id && (item.SectionId == section.Id || item.SectionId == null))
                .OrderBy(item => item.Position).ThenBy(item => item.Id).ToListAsync(cancellationToken);
            List<TaskItem> loose = subtasks.Where(item => item.SectionId is null).ToList();
            sections.RemoveSection(section, new SectionContents<TaskItem>(subtasks.Where(item => item.SectionId is not null).ToList(), loose));
            db.SubtaskSections.Remove(section);
            activity.Record(task, new ActivityChange(ActivityKind.SubtaskSectionRemoved, From: section.Name));
        }, cancellationToken);

    /// <summary>A task's subtask sections in order, tracked.</summary>
    private async Task<List<SubtaskSection>> ReadSectionsAsync(long taskId, CancellationToken cancellationToken) =>
        await db.SubtaskSections.Where(section => section.TaskId == taskId)
            .OrderBy(section => section.Position).ThenBy(section => section.Id).ToListAsync(cancellationToken);
}
