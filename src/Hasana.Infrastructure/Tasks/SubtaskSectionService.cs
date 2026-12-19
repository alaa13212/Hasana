using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Sections;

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
            SubtaskSection section = (await db.SectionsOfTask(task.Id).ReadAsync(cancellationToken)).Require(form.SectionId);
            string previous = section.Name;
            if (section.Rename(form.Name))
                activity.Record(task, new ActivityChange(ActivityKind.SubtaskSectionRenamed, previous, section.Name));
        }, cancellationToken);
    }

    public async Task MoveSectionAsync(MoveSectionForm form, CancellationToken cancellationToken) =>
        await changes.ChangeTaskAsync(form.OwnerId, async task =>
        {
            List<SubtaskSection> sections = await db.SectionsOfTask(task.Id).ReadAsync(cancellationToken);
            SubtaskSection section = sections.Require(form.SectionId);
            if (sections.Move(section, form.Places))
                activity.Record(task, new ActivityChange(ActivityKind.SubtaskSectionMoved, To: section.Name));
        }, cancellationToken);

    public async Task RemoveSectionAsync(RemoveSectionForm form, CancellationToken cancellationToken) =>
        await changes.ChangeTaskAsync(form.OwnerId, async task =>
        {
            OrderedSections<SubtaskSection, TaskItem> ordered = db.SectionsOfTask(task.Id);
            List<SubtaskSection> sections = await ordered.ReadAsync(cancellationToken);
            SubtaskSection section = sections.Require(form.SectionId);
            await ordered.RemoveAsync(sections, section, cancellationToken);
            db.SubtaskSections.Remove(section);
            activity.Record(task, new ActivityChange(ActivityKind.SubtaskSectionRemoved, From: section.Name));
        }, cancellationToken);
}
