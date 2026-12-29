using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Domain.Forms;
using Hasana.Domain.Positions;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Rules;
using Hasana.Infrastructure.Sections;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class RemovedSections(HasanaDbContext db, IRuleChecks ruleChecks, IJobQueue jobs, TimeProvider clock) : IRemovedSections
{
    public async Task RemoveAsync(RemoveSectionForm form, CancellationToken cancellationToken)
    {
        OrderedSections<Section, TaskHome> ordered = db.SectionsOfProject(form.OwnerId);
        List<Section> sections = await ordered.ReadAsync(cancellationToken);
        Section section = sections.Require(form.SectionId);
        List<TaskHome> held = await HomesIn(form.OwnerId).Where(home => home.SectionId == section.Id).OrderBy(home => home.Position).ThenBy(home => home.TaskId).ToListAsync(cancellationToken);
        RemovedSection removed = new()
        {
            Id = section.Id,
            ProjectId = section.ProjectId,
            Name = section.Name,
            Position = section.Position,
            RemovedAt = clock.GetUtcNow(),
            TaskIds = held.Select(home => home.TaskId).ToArray(),
            FoldedByIds = await db.SectionFolds.Where(fold => fold.SectionId == section.Id).Select(fold => fold.PersonId).ToArrayAsync(cancellationToken),
            FormIds = await db.Forms.IgnoreQueryFilters().Where(item => item.SectionId == section.Id).Select(item => item.Id).ToArrayAsync(cancellationToken),
            FormOptionIds = await db.FormOptions.IgnoreQueryFilters().Where(option => option.SectionId == section.Id).Select(option => option.Id).ToArrayAsync(cancellationToken),
        };
        await ordered.RemoveAsync(sections, section, cancellationToken);
        foreach (TaskHome home in held)
            home.RemovedSectionId = removed.Id;

        db.RemovedSections.Add(removed);
        db.Sections.Remove(section);
        await jobs.EnqueueAtAsync(new RemovedSectionExpiry(removed.Id), removed.RemovedAt + RemovedSection.UNDO_LIFETIME, cancellationToken);
    }

    public async Task RestoreAsync(RemoveSectionForm form, CancellationToken cancellationToken)
    {
        List<Section> sections = await db.SectionsOfProject(form.OwnerId).ReadAsync(cancellationToken);
        if (sections.Exists(kept => kept.Id == form.SectionId))
            return;

        RemovedSection? removed = await db.RemovedSections.SingleOrDefaultAsync(section => section.Id == form.SectionId && section.ProjectId == form.OwnerId, cancellationToken);
        if (removed?.CanRestore(clock.GetUtcNow()) != true)
            throw new RefusedException(Refusal.UndoExpired);

        Section restored = new() { Id = removed.Id, ProjectId = removed.ProjectId, Name = removed.Name };
        sections.Insert(Math.Min(removed.Position - 1, sections.Count), restored);
        PositionedList.Number(sections);
        db.Sections.Add(restored);
        await PutTasksBackAsync(removed, cancellationToken);
        await PutFormsBackAsync(removed, cancellationToken);
        db.SectionFolds.AddRange(removed.FoldedByIds.Select(personId => new SectionFold { PersonId = personId, SectionId = removed.Id }));
        db.RemovedSections.Remove(removed);
        db.RuleGoneNames.RemoveRange(await db.RuleGoneNames.Where(name => name.Thing == RuleThing.Section && name.ThingId == removed.Id).ToListAsync(cancellationToken));
        await ruleChecks.QueueUsersAsync(new NamedThings(RuleThing.Section, [removed.Id]), cancellationToken);
    }

    private IQueryable<TaskHome> HomesIn(long projectId) => db.TaskHomes.IgnoreQueryFilters().Where(home => home.ProjectId == projectId);

    private async Task PutTasksBackAsync(RemovedSection removed, CancellationToken cancellationToken)
    {
        List<TaskHome> loose = await HomesIn(removed.ProjectId).Where(home => home.SectionId == null).OrderBy(home => home.Position).ThenBy(home => home.TaskId).ToListAsync(cancellationToken);
        Dictionary<long, TaskHome> returning = loose.Where(home => home.RemovedSectionId == removed.Id).ToDictionary(home => home.TaskId);
        PositionedList.Number(loose.Where(home => !returning.ContainsKey(home.TaskId)));
        foreach (TaskHome home in returning.Values)
            home.SectionId = removed.Id;

        PositionedList.Number(removed.TaskIds.Where(returning.ContainsKey).Select(taskId => returning[taskId]));
    }

    /// <summary>Has the Forms and options that named the section, and name none since, name it again.</summary>
    private async Task PutFormsBackAsync(RemovedSection removed, CancellationToken cancellationToken)
    {
        foreach (Form naming in await db.Forms.IgnoreQueryFilters().Where(item => removed.FormIds.Contains(item.Id) && item.ProjectId == removed.ProjectId && item.SectionId == null).ToListAsync(cancellationToken))
            naming.SectionId = removed.Id;

        foreach (FormOption option in await db.FormOptions.IgnoreQueryFilters().Where(option => removed.FormOptionIds.Contains(option.Id) && option.SectionId == null && option.Question.IsSectionPicker).ToListAsync(cancellationToken))
            option.SectionId = removed.Id;
    }
}
