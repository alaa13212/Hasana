using System.Text.Json.Nodes;
using Hasana.Application.Calendar;
using Hasana.Application.Teams;
using Hasana.Domain.Calendar;
using Hasana.Domain.Import;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class ProjectLoader(HasanaDbContext db, IImportedWork imported, IImportPeople people, IRawCrawl crawl, IImportTasks tasks, IImportTaskTemplates taskTemplates, IImportStatusUpdates statusUpdates, IWorkingCalendarService calendars, ITeamRights teamRights, IMarkdownText markdown, TimeProvider clock) : IProjectLoader
{
    /// <summary>How many listed tasks, with their subtasks, are added at once.</summary>
    private const int TASKS_PER_BATCH = 100;

    public async Task LoadAsync(ProjectLoad load, CancellationToken cancellationToken)
    {
        AsanaProject asana = await db.AsanaProjects.AsNoTracking().SingleAsync(project => project.Id == load.AsanaProjectId, cancellationToken);
        await imported.RemoveAsync(new ImportRemoval(load.LoadId, asana.Gid), cancellationToken);
        StoredRawItems items = crawl.ItemsOf(asana.Id);
        JsonObject record = await items.ReadAsync(RawItemKind.Project, asana.Gid, cancellationToken) as JsonObject ?? throw new InvalidOperationException($"The crawl holds no record of the project {asana.Gid}.");
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        ProjectFacts facts = new(asana, record, await crawl.ReadDefinitionsAsync(RawItemKind.CustomFields, cancellationToken), load.LoadId)
        {
            Sections = await items.ReadListAsync(RawItemKind.Sections, asana.Gid, cancellationToken),
            StatusUpdates = await items.ReadListAsync(RawItemKind.StatusUpdates, asana.Gid, cancellationToken),
            RefusedLists = await items.ReadRefusedAsync(RefusedList.OF_PROJECT, [asana.Gid], cancellationToken),
            Now = clock.GetUtcNow(),
            Calendar = calendar,
        };
        facts = facts with { Mentioned = await people.EnsureListedAsync(facts.Notes.Mentioned.ToList(), cancellationToken) };
        ProjectStructure structure = await AddStructureAsync(facts, cancellationToken);
        await statusUpdates.AddAsync(facts, structure, cancellationToken);
        BuildScope scope = new()
        {
            Source = structure.Source,
            StarterId = load.StarterId,
            Now = clock.GetUtcNow(),
            Calendar = calendar,
            Language = await db.Organisations.AsNoTracking().Select(organisation => organisation.DefaultLanguage).SingleAsync(cancellationToken),
            ProjectId = structure.Project.Id,
            ProjectKind = structure.Project.Kind,
            TeamId = structure.Project.TeamId,
            SectionIds = structure.SectionIds,
            Fields = structure.Fields,
        };
        JsonArray listed = await items.ReadListAsync(RawItemKind.Tasks, asana.Gid, cancellationToken) ?? [];
        foreach (JsonObject[] chunk in listed.OfType<JsonObject>().Chunk(TASKS_PER_BATCH))
            await tasks.AddAsync(new ImportBatch(scope, items, chunk), cancellationToken);

        await taskTemplates.AddAsync(scope, items, cancellationToken);
    }

    private async Task<ProjectStructure> AddStructureAsync(ProjectFacts facts, CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<string, long> members = ProjectStructure.IsPrivate(facts.Record)
            ? await people.EnsureAsync(facts.Record["members"].RecordsOf().Select(AsanaPerson.OfUser).OfType<AsanaPerson>().ToList(), cancellationToken)
            : new Dictionary<string, long>();
        ProjectStructure structure = null!;
        await db.ChangeHoldingImportAsync(async () =>
        {
            ProjectMapping mapping = await db.ProjectMappings.AsNoTracking().SingleAsync(row => row.ProjectId == facts.Asana.Id, cancellationToken);
            structure = new ProjectStructure(facts, mapping, markdown);
            structure.Project.Members.AddRange(members.Values.Distinct().Select(personId => new ProjectMember { PersonId = personId }));
            await NameOwnerAsync(structure, AsanaPerson.OfUser(facts.Record["owner"]), cancellationToken);
            await imported.AddAsync(new ImportAddition(facts.LoadId, structure.Rows()) { Report = structure.Report.Entries }, cancellationToken);
        });
        structure.ReadIds();
        return structure;
    }

    /// <summary>Makes the Asana owner the Project owner when they work on the owning team's projects, holding their row; else reports that the project has none.</summary>
    private async Task NameOwnerAsync(ProjectStructure structure, AsanaPerson? asanaOwner, CancellationToken cancellationToken)
    {
        if (asanaOwner is not { } owner)
            return;

        if (await people.FindAsync(owner, cancellationToken) is { } personId && await CanOwnAsync(personId, structure.Project, cancellationToken))
            structure.Project.OwnerId = personId;
        else
            structure.Report.Add(new ReportedLoss(ImportReportKind.OwnerDropped, owner.Name));
    }

    private async Task<bool> CanOwnAsync(long personId, Project project, CancellationToken cancellationToken)
    {
        await db.HoldPersonAsync(personId, cancellationToken);
        return await db.People.AnyAsync(person => person.Id == personId && person.DeactivatedAt == null, cancellationToken)
               && Project.CanBeOwner(await teamRights.GetAsync(personId, project.TeamId, cancellationToken));
    }
}
