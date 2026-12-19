using System.Text.Json.Nodes;
using Hasana.Application.Calendar;
using Hasana.Domain.Import;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class ProjectLoader(HasanaDbContext db, IImportedWork imported, IImportPeople people, IRawCrawl crawl, IImportTasks tasks, IWorkingCalendarService calendars, TimeProvider clock) : IProjectLoader
{
    /// <summary>How many listed tasks, with their subtasks, are added at once.</summary>
    private const int TASKS_PER_BATCH = 100;

    public async Task LoadAsync(ProjectLoad load, CancellationToken cancellationToken)
    {
        AsanaProject asana = await db.AsanaProjects.AsNoTracking().Include(project => project.Mapping).SingleAsync(project => project.Id == load.AsanaProjectId, cancellationToken);
        long teamId = asana.Mapping?.TeamId ?? throw new InvalidOperationException($"The crawled project {asana.Gid} has no team.");
        await imported.RemoveAsync(new ImportRemoval(load.LoadId, asana.Gid), cancellationToken);
        RawProjectItems items = crawl.ItemsOf(asana.Id);
        JsonObject record = await items.ReadAsync(RawItemKind.Project, asana.Gid, cancellationToken) as JsonObject ?? throw new InvalidOperationException($"The crawl holds no record of the project {asana.Gid}.");
        ProjectStructure structure = await AddStructureAsync(new ProjectFacts(asana, record, await items.ReadAsync(RawItemKind.Sections, asana.Gid, cancellationToken) as JsonArray,
            await crawl.ReadDefinitionsAsync(RawItemKind.CustomFields, cancellationToken), teamId, load.LoadId, clock.GetUtcNow()), cancellationToken);
        BuildScope scope = new()
        {
            LoadId = load.LoadId,
            StarterId = load.StarterId,
            Now = clock.GetUtcNow(),
            Calendar = await calendars.ReadCalendarAsync(clock, cancellationToken),
            ProjectId = structure.Project.Id,
            ProjectGid = asana.Gid,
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
        ProjectStructure structure = new(facts);
        if (structure.IsPrivateToMembers)
        {
            IReadOnlyDictionary<string, long> members = await people.EnsureAsync(facts.Record["members"].RecordsOf().Select(AsanaPerson.Of).OfType<AsanaPerson>().ToList(), cancellationToken);
            foreach (long personId in members.Values.Distinct())
                structure.Project.Members.Add(new ProjectMember { PersonId = personId });
        }

        await imported.AddAsync(facts.LoadId, structure.Rows(), cancellationToken);
        structure.ReadIds();
        return structure;
    }
}
