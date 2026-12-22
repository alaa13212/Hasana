using System.Text.Json.Nodes;
using Hasana.Application.Calendar;
using Hasana.Application.Teams;
using Hasana.Domain.Calendar;
using Hasana.Domain.Import;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class ProjectLoader(HasanaDbContext db, IImportedWork imported, IImportPeople people, IRawCrawl crawl, IImportTasks tasks, IWorkingCalendarService calendars, ITeamRights teamRights, TimeProvider clock) : IProjectLoader
{
    /// <summary>How many listed tasks, with their subtasks, are added at once.</summary>
    private const int TASKS_PER_BATCH = 100;

    public async Task LoadAsync(ProjectLoad load, CancellationToken cancellationToken)
    {
        AsanaProject asana = await db.AsanaProjects.AsNoTracking().Include(project => project.Mapping).SingleAsync(project => project.Id == load.AsanaProjectId, cancellationToken);
        if (asana.Mapping is not { TeamId: { } teamId } mapping)
            throw new InvalidOperationException($"The crawled project {asana.Gid} has no team.");

        await imported.RemoveAsync(new ImportRemoval(load.LoadId, asana.Gid), cancellationToken);
        RawProjectItems items = crawl.ItemsOf(asana.Id);
        JsonObject record = await items.ReadAsync(RawItemKind.Project, asana.Gid, cancellationToken) as JsonObject ?? throw new InvalidOperationException($"The crawl holds no record of the project {asana.Gid}.");
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        ProjectStructure structure = await AddStructureAsync(new ProjectFacts(asana, mapping, record, await crawl.ReadDefinitionsAsync(RawItemKind.CustomFields, cancellationToken), load.LoadId)
        {
            Sections = await items.ReadAsync(RawItemKind.Sections, asana.Gid, cancellationToken) as JsonArray,
            StatusUpdates = await items.ReadAsync(RawItemKind.StatusUpdates, asana.Gid, cancellationToken) as JsonArray,
            TeamId = teamId,
            Now = clock.GetUtcNow(),
            Calendar = calendar,
        }, cancellationToken);
        BuildScope scope = new()
        {
            LoadId = load.LoadId,
            StarterId = load.StarterId,
            Now = clock.GetUtcNow(),
            Calendar = calendar,
            ProjectId = structure.Project.Id,
            ProjectGid = asana.Gid,
            ProjectKind = structure.Project.Kind,
            ReportSource = structure.ReportSource,
            TeamId = teamId,
            SectionIds = structure.SectionIds,
            Fields = structure.Fields,
        };
        JsonArray listed = await items.ReadAsync(RawItemKind.Tasks, asana.Gid, cancellationToken) as JsonArray ?? [];
        foreach (JsonObject[] chunk in listed.OfType<JsonObject>().Chunk(TASKS_PER_BATCH))
            await tasks.AddAsync(new ImportBatch(scope, items, chunk), cancellationToken);
    }

    private async Task<ProjectStructure> AddStructureAsync(ProjectFacts facts, CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<string, long> members = ProjectStructure.IsPrivate(facts.Record)
            ? await people.EnsureAsync(facts.Record["members"].RecordsOf().Select(AsanaPerson.Of).OfType<AsanaPerson>().ToList(), cancellationToken)
            : new Dictionary<string, long>();
        ProjectStructure structure = null!;
        await db.ChangeHoldingImportAsync(async () =>
        {
            structure = new ProjectStructure(facts);
            structure.Project.Members.AddRange(members.Values.Distinct().Select(personId => new ProjectMember { PersonId = personId }));
            await NameOwnerAsync(structure, AsanaPerson.Of(facts.Record["owner"]), cancellationToken);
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
