using System.Text.Json.Nodes;
using Hasana.Application.Teams;
using Hasana.Domain;
using Hasana.Domain.Import;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class PortfolioLoader(HasanaDbContext db, IImportedWork imported, IImportPeople people, IRawCrawl crawl, ITeamRights teamRights, TimeProvider clock) : IPortfolioLoader
{
    public async Task LoadAsync(PortfolioLoad load, CancellationToken cancellationToken)
    {
        ImportLoadPortfolio planned = await db.ImportLoadPortfolios.AsNoTracking().Include(row => row.Portfolio)
            .SingleAsync(row => row.LoadId == load.LoadId && row.PortfolioId == load.AsanaPortfolioId, cancellationToken);
        await imported.RemoveAsync(new ImportRemoval(load.LoadId, planned.Portfolio.Gid), cancellationToken);
        PortfolioFacts? facts = planned.TeamId is null ? null : await ReadFactsAsync(planned.Portfolio, cancellationToken);
        if (facts is { Visibility: ItemVisibility.Private })
            await people.EnsureAsync(facts.Shares.Where(share => !share.IsTeam).Select(share => share.Member).ToList(), cancellationToken);

        IReadOnlyDictionary<string, JsonObject> definitions = await crawl.ReadDefinitionsAsync(RawItemKind.CustomFields, cancellationToken);
        await db.ChangeHoldingImportAsync(async () =>
        {
            db.ChangeTracker.Clear();
            if (!await db.ImportLoads.Running().AnyAsync(row => row.Id == load.LoadId, cancellationToken))
                throw new ImportEndedException();

            ImportReport report = new(new ImportSource(load.LoadId, planned.Portfolio.Gid, facts?.Name ?? planned.Portfolio.Name));
            if (facts is null || planned.TeamId is not { } teamId)
            {
                report.Add(new ReportedLoss(ImportReportKind.PortfolioArchived));
            }
            else
            {
                Portfolio portfolio = new()
                {
                    Name = facts.Name,
                    TeamId = teamId,
                    Visibility = facts.Visibility,
                    CreatedAt = facts.Record["created_at"].AsMoment() ?? clock.GetUtcNow(),
                    ImportLoadId = load.LoadId,
                    AsanaGid = facts.Asana.Gid,
                };
                await AddAsync(new Arrival(facts, portfolio, report), definitions, cancellationToken);
            }

            db.ImportReportEntries.AddRange(report.Entries);
            await db.SaveChangesAsync(cancellationToken);
            db.ChangeTracker.Clear();
        });
    }

    private async Task<PortfolioFacts> ReadFactsAsync(AsanaPortfolio asana, CancellationToken cancellationToken)
    {
        RawProjectItems items = crawl.SharedItems;
        JsonObject record = (await crawl.ReadDefinitionsAsync(RawItemKind.Portfolios, cancellationToken)).GetValueOrDefault(asana.Gid)
                            ?? await items.ReadAsync(RawItemKind.Portfolio, asana.Gid, cancellationToken) as JsonObject
                            ?? throw new InvalidOperationException($"The crawl holds no record of the portfolio {asana.Gid}.");
        JsonNode listed = await items.ReadAsync(RawItemKind.PortfolioItems, asana.Gid, cancellationToken)
                          ?? throw new InvalidOperationException($"The crawl holds no items of the portfolio {asana.Gid}.");
        IEnumerable<PortfolioShare?> shares = await items.ReadAsync(RawItemKind.PortfolioMembers, asana.Gid, cancellationToken) is { } memberships
            ? memberships.RecordsOf().Select(PortfolioShare.Of)
            : record["members"].RecordsOf().Select(PortfolioShare.OfListed);
        return new PortfolioFacts(asana, record, listed.RecordsOf().Where(item => item.GidOf() is not null).DistinctBy(item => item.GidOf()).ToList(),
            shares.OfType<PortfolioShare>().DistinctBy(share => share.Member.Gid).ToList());
    }

    /// <summary>Saves the portfolio with its fields and members, then adds its items with their values, which refer to the saved fields.</summary>
    private async Task AddAsync(Arrival arrival, IReadOnlyDictionary<string, JsonObject> definitions, CancellationToken cancellationToken)
    {
        FieldPlan<PortfolioField, PortfolioFieldOption> fields = new(arrival.Facts.Record, definitions);
        arrival.Portfolio.Fields.AddRange(fields.Fields);
        foreach (PortfolioShare share in arrival.Facts.Shares)
            await ShareAsync(arrival, share, cancellationToken);

        db.Portfolios.Add(arrival.Portfolio);
        await db.SaveChangesAsync(cancellationToken);
        await AddItemsAsync(arrival, fields.ReadIds(), cancellationToken);
    }

    /// <summary>Makes a user of a private portfolio who does not work on the owning team's projects a Portfolio member, and reports the editing or, for an Asana team, the access lost.</summary>
    private async Task ShareAsync(Arrival arrival, PortfolioShare share, CancellationToken cancellationToken)
    {
        (PortfolioFacts _, Portfolio portfolio, ImportReport report) = arrival;
        bool isPrivate = portfolio.Visibility == ItemVisibility.Private;
        if (share.IsTeam)
        {
            if ((isPrivate || share.CanEdit) && !await BecameAsync(share.Member, portfolio.TeamId, cancellationToken))
                report.Add(new ReportedLoss(isPrivate ? ImportReportKind.PortfolioTeamDropped : ImportReportKind.PortfolioEditingLost, share.Member.Name));

            return;
        }

        long? personId = await people.FindAsync(share.Member, cancellationToken);
        if (personId is { } known && (await teamRights.GetAsync(known, portfolio.TeamId, cancellationToken)).Has(TeamRight.WorkOnProjects))
            return;

        if (isPrivate && personId is { } reader && portfolio.Members.All(member => member.PersonId != reader))
            portfolio.Members.Add(new PortfolioMember { PersonId = reader });

        if (share.CanEdit)
            report.Add(new ReportedLoss(ImportReportKind.PortfolioEditingLost, share.Member.Name));
    }

    /// <summary>Whether crawled projects of the Asana team <paramref name="asanaTeam" /> go to the team with <paramref name="teamId" />.</summary>
    private Task<bool> BecameAsync(AsanaPerson asanaTeam, long teamId, CancellationToken cancellationToken) =>
        db.ProjectMappings.Crawled().AnyAsync(row => row.TeamId == teamId && row.AsanaTeamName == asanaTeam.Name, cancellationToken);

    /// <summary>Lists what the load brought in of the portfolio's items, in Asana's order, and reports the others.</summary>
    private async Task AddItemsAsync(Arrival arrival, IReadOnlyDictionary<string, FieldMap> fields, CancellationToken cancellationToken)
    {
        (PortfolioFacts facts, Portfolio portfolio, ImportReport report) = arrival;
        string[] gids = facts.Items.Select(item => item.GidOf()!).ToArray();
        Dictionary<string, long> projects = await IdsOfAsync(db.Projects.Where(project => project.ImportLoadId == portfolio.ImportLoadId), gids, cancellationToken);
        Dictionary<string, long> portfolios = await IdsOfAsync(db.Portfolios.Where(other => other.ImportLoadId == portfolio.ImportLoadId && other.Id != portfolio.Id), gids, cancellationToken);
        foreach (JsonObject listed in facts.Items)
        {
            string gid = listed.GidOf()!;
            PortfolioItem item = new() { PortfolioId = portfolio.Id };
            if (projects.TryGetValue(gid, out long projectId))
                item.ProjectId = projectId;
            else if (portfolios.TryGetValue(gid, out long nestedId))
                item.NestedPortfolioId = nestedId;
            else
            {
                report.Add(new ReportedLoss(ImportReportKind.PortfolioItemDropped, listed["name"].AsText()));
                continue;
            }

            foreach ((long fieldId, FieldAnswer answer) in FieldMap.AnswersIn(listed, fields))
            {
                PortfolioFieldValue value = new() { PortfolioFieldId = fieldId };
                value.Set(answer);
                item.Values.Add(value);
            }

            db.PortfolioItems.Add(item);
        }
    }

    /// <summary>The ids of those of <paramref name="rows" /> made from the Asana records <paramref name="gids" />, by their Asana ids.</summary>
    private static Task<Dictionary<string, long>> IdsOfAsync<T>(IQueryable<T> rows, string[] gids, CancellationToken cancellationToken) where T : class, IImported, INamed =>
        rows.Where(row => gids.Contains(row.AsanaGid)).Select(row => new { row.Id, Gid = row.AsanaGid! }).ToDictionaryAsync(row => row.Gid, row => row.Id, cancellationToken);

    /// <summary>A portfolio being made, from what, and the report of what it loses.</summary>
    private readonly record struct Arrival(PortfolioFacts Facts, Portfolio Portfolio, ImportReport Report);
}
