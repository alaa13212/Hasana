using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class ImportStatusUpdates(HasanaDbContext db, IImportedWork imported, IImportPeople people, IMarkdownText markdown) : IImportStatusUpdates
{
    public async Task AddAsync(ProjectFacts facts, ProjectStructure structure, CancellationToken cancellationToken)
    {
        if (structure.Project.Kind == ProjectKind.Backlog)
            return;

        IReadOnlyList<PostedStatusUpdate> posted = PostedStatusUpdate.ListOf(facts.StatusUpdates, structure.Project.CreatedAt);
        if (posted.Count == 0)
            return;

        StatusUpdateBuilder builder = new(structure, facts.Calendar, markdown) { Authors = await EnsureAuthorsAsync(posted, cancellationToken) };
        foreach (PostedStatusUpdate update in posted)
            builder.Add(update);

        await imported.AddAsync(new ImportAddition(structure.Source.LoadId, builder.Updates) { Report = builder.Report }, cancellationToken);
    }

    /// <summary>The ids of the people the authors of <paramref name="posted" /> are, by Asana id, without those Asana does not list among its users.</summary>
    private async Task<IReadOnlyDictionary<string, long>> EnsureAuthorsAsync(IReadOnlyList<PostedStatusUpdate> posted, CancellationToken cancellationToken)
    {
        Dictionary<string, AsanaPerson> named = posted.Select(update => update.Author).OfType<AsanaPerson>().DistinctBy(author => author.Gid).ToDictionary(author => author.Gid);
        string[] listed = await db.AsanaUsers.AsNoTracking().Where(user => named.Keys.Contains(user.Gid)).Select(user => user.Gid).ToArrayAsync(cancellationToken);
        IReadOnlyDictionary<string, long> known = await people.EnsureAsync(listed.Select(gid => named[gid]).ToList(), cancellationToken);
        return listed.ToDictionary(gid => gid, gid => known[gid]);
    }
}
