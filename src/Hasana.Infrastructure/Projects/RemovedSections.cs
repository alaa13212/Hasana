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
using Hasana.Infrastructure.Sections;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class RemovedSections(HasanaDbContext db, IJobQueue jobs, TimeProvider clock) : IRemovedSections
{
    public async Task RemoveAsync(RemoveSectionForm form, CancellationToken cancellationToken)
    {
        OrderedSections<Section, TaskHome> ordered = db.SectionsOfProject(form.OwnerId);
        List<Section> sections = await ordered.ReadAsync(cancellationToken);
        Section section = sections.Require(form.SectionId);
        List<TaskHome> held = await HomesIn(form.OwnerId).Where(home => home.SectionId == section.Id).OrderBy(home => home.Position).ThenBy(home => home.TaskId).ToListAsync(cancellationToken);
        List<Form> forms = await db.Forms.IgnoreQueryFilters().Where(item => item.SectionId == section.Id).ToListAsync(cancellationToken);
        List<FormOption> options = await db.FormOptions.IgnoreQueryFilters().Where(option => option.SectionId == section.Id).ToListAsync(cancellationToken);
        RemovedSection removed = new()
        {
            Id = section.Id,
            ProjectId = section.ProjectId,
            Name = section.Name,
            EarlierIds = await EarlierThanAsync(section, sections, cancellationToken),
            RemovedAt = clock.GetUtcNow(),
            TaskIds = held.Select(home => home.TaskId).ToArray(),
            FoldedByIds = await db.SectionFolds.Where(fold => fold.SectionId == section.Id).Select(fold => fold.PersonId).ToArrayAsync(cancellationToken),
            FormIds = forms.Select(item => item.Id).ToArray(),
            FormOptionIds = options.Select(option => option.Id).ToArray(),
        };
        await ordered.RemoveAsync(sections, section, cancellationToken);
        foreach (TaskHome home in held)
            home.RemovedSectionId = removed.Id;

        foreach (Form naming in forms)
            naming.HasLostSection = true;

        foreach (FormOption option in options)
            option.HasLostSection = true;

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
        sections.Insert(removed.PlaceAmong(sections.ConvertAll(section => section.Id)), restored);
        PositionedList.Number(sections);
        db.Sections.Add(restored);
        await PutTasksBackAsync(removed, cancellationToken);
        await PutFormsBackAsync(removed, cancellationToken);
        db.SectionFolds.AddRange(removed.FoldedByIds.Select(personId => new SectionFold { PersonId = personId, SectionId = removed.Id }));
        db.RemovedSections.Remove(removed);
        db.RuleGoneNames.RemoveRange(await db.RuleGoneNames.Where(name => name.Thing == RuleThing.Section && name.ThingId == removed.Id).ToListAsync(cancellationToken));
    }

    private IQueryable<TaskHome> HomesIn(long projectId) => db.TaskHomes.IgnoreQueryFilters().Where(home => home.ProjectId == projectId);

    /// <summary>The ids of the sections before <paramref name="section" /> among <paramref name="standing" />, in order, with the removed ones of its project in their places.</summary>
    private async Task<long[]> EarlierThanAsync(Section section, List<Section> standing, CancellationToken cancellationToken)
    {
        List<long> orderedIds = standing.ConvertAll(kept => kept.Id);
        foreach (RemovedSection removed in await db.RemovedSections.AsNoTracking().Where(removed => removed.ProjectId == section.ProjectId).OrderByDescending(removed => removed.RemovedAt).ThenBy(removed => removed.Id).ToListAsync(cancellationToken))
            orderedIds.Insert(removed.PlaceAmong(orderedIds), removed.Id);

        return orderedIds.TakeWhile(id => id != section.Id).ToArray();
    }

    private async Task PutTasksBackAsync(RemovedSection removed, CancellationToken cancellationToken)
    {
        List<TaskHome> loose = await HomesIn(removed.ProjectId).Where(home => home.SectionId == null).OrderBy(home => home.Position).ThenBy(home => home.TaskId).ToListAsync(cancellationToken);
        Dictionary<long, TaskHome> returning = loose.Where(home => home.RemovedSectionId == removed.Id).ToDictionary(home => home.TaskId);
        PositionedList.Number(loose.Where(home => !returning.ContainsKey(home.TaskId)));
        foreach (TaskHome home in returning.Values)
            home.SectionId = removed.Id;

        PositionedList.Number(removed.TaskIds.Where(returning.ContainsKey).Select(taskId => returning[taskId]));
    }

    /// <summary>Has the Forms and options that named the section, and still tell that it is gone, name it again.</summary>
    private async Task PutFormsBackAsync(RemovedSection removed, CancellationToken cancellationToken)
    {
        foreach (Form naming in await db.Forms.IgnoreQueryFilters().Where(item => removed.FormIds.Contains(item.Id) && item.ProjectId == removed.ProjectId && item.HasLostSection).ToListAsync(cancellationToken))
            (naming.SectionId, naming.HasLostSection) = (removed.Id, false);

        foreach (FormOption option in await db.FormOptions.IgnoreQueryFilters().Where(option => removed.FormOptionIds.Contains(option.Id) && option.HasLostSection).ToListAsync(cancellationToken))
            (option.SectionId, option.HasLostSection) = (removed.Id, false);
    }
}
