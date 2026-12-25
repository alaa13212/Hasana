using System.Text.Json.Nodes;
using Hasana.Application.Teams;
using Hasana.Domain;
using Hasana.Domain.Extensions;
using Hasana.Domain.Import;
using Hasana.Domain.Names;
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
        string name = planned.Portfolio.Name.AsPlainName(DisplayName.MAX_LENGTH);
        PortfolioFacts? facts = planned.TeamId is null ? null : await ReadFactsAsync(load.LoadId, planned.Portfolio.Gid, cancellationToken);
        if (facts is { Visibility: ItemVisibility.Private })
            await people.EnsureAsync(facts.Shares.Where(share => !share.IsTeam).Select(share => share.Member).ToList(), cancellationToken);

        IReadOnlyDictionary<string, JsonObject> definitions = await crawl.ReadDefinitionsAsync(RawItemKind.CustomFields, cancellationToken);
        await db.ChangeHoldingImportAsync(async () =>
        {
            db.ChangeTracker.Clear();
            if (!await db.ImportLoads.Running().AnyAsync(row => row.Id == load.LoadId, cancellationToken))
                throw new ImportEndedException();

            ImportReport report = new(new ImportSource(load.LoadId, planned.Portfolio.Gid, name));
            if (facts is null || planned.TeamId is not { } teamId)
                report.Add(new ReportedLoss(planned.Portfolio.IsArchived ? ImportReportKind.PortfolioArchived : ImportReportKind.PortfolioUnavailable));
            else
            {
                Portfolio portfolio = new()
                {
                    Name = name,
                    TeamId = teamId,
                    Visibility = facts.Visibility,
                    CreatedAt = facts.Record["created_at"].AsMoment() ?? clock.GetUtcNow(),
                    ImportLoadId = load.LoadId,
                    AsanaGid = planned.Portfolio.Gid,
                };
                await AddAsync(new Arrival(facts, portfolio, report), definitions, cancellationToken);
            }

            db.ImportReportEntries.AddRange(report.Entries);
            await db.SaveChangesAsync(cancellationToken);
            db.ChangeTracker.Clear();
        });
    }

    private async Task<PortfolioFacts> ReadFactsAsync(long loadId, string gid, CancellationToken cancellationToken)
    {
        StoredRawItems items = crawl.SharedItems;
        JsonObject record = await crawl.Portfolios.ReadAsync(gid, cancellationToken) ?? throw new InvalidOperationException($"The crawl holds no record of the portfolio {gid}.");
        JsonNode listed = await items.ReadAsync(RawItemKind.PortfolioItems, gid, cancellationToken) ?? throw new InvalidOperationException($"The crawl holds no items of the portfolio {gid}.");
        IEnumerable<PortfolioShare?> shares = await items.ReadLatestAsync(RawItemKind.PortfolioMembers, gid, cancellationToken) is { } memberships
            ? memberships.RecordsOf().Select(PortfolioShare.Of)
            : record["members"].RecordsOf().Select(PortfolioShare.OfListed);
        List<JsonObject> held = listed.RecordsOf().Where(item => item.GidOf() is not null).DistinctBy(item => item.GidOf()).ToList();
        return new PortfolioFacts(record, held, shares.Prepend(PortfolioShare.OfOwner(record)).OfType<PortfolioShare>().DistinctBy(share => share.Member.Gid).ToList())
        {
            ItemRecords = record["custom_field_settings"].RecordsOf().Any() ? await ReadItemRecordsAsync(loadId, held, cancellationToken) : new Dictionary<string, JsonObject>(),
        };
    }

    /// <summary>Asana's records of the projects and portfolios among <paramref name="held" /> that the load brought in, by their Asana ids.</summary>
    private async Task<IReadOnlyDictionary<string, JsonObject>> ReadItemRecordsAsync(long loadId, List<JsonObject> held, CancellationToken cancellationToken)
    {
        string[] gids = held.Select(item => item.GidOf()!).ToArray();
        Dictionary<string, JsonObject?> records = new();
        var projects = await db.AsanaProjects.Where(asana => gids.Contains(asana.Gid) && db.Projects.Any(project => project.ImportLoadId == loadId && project.AsanaGid == asana.Gid))
            .Select(asana => new { asana.Id, asana.Gid }).ToListAsync(cancellationToken);
        foreach (var project in projects)
            records[project.Gid] = await crawl.ItemsOf(project.Id).ReadAsync(RawItemKind.Project, project.Gid, cancellationToken) as JsonObject;

        RawPortfolios portfolios = crawl.Portfolios;
        foreach (string gid in await db.Portfolios.Where(portfolio => portfolio.ImportLoadId == loadId && gids.Contains(portfolio.AsanaGid)).Select(portfolio => portfolio.AsanaGid!).ToListAsync(cancellationToken))
            records[gid] = await portfolios.ReadAsync(gid, cancellationToken);

        return records.Where(record => record.Value is not null).ToDictionary(record => record.Key, record => record.Value!);
    }

    /// <summary>Saves the portfolio with its fields and members, holding the people it is shared with, then adds its items with their values, which refer to the saved fields.</summary>
    private async Task AddAsync(Arrival arrival, IReadOnlyDictionary<string, JsonObject> definitions, CancellationToken cancellationToken)
    {
        FieldPlan<PortfolioField, PortfolioFieldOption> fields = new(arrival.Facts.Record, definitions);
        arrival.Portfolio.Fields.AddRange(fields.Fields);
        List<FoundShare> shares = new();
        foreach (PortfolioShare share in arrival.Facts.Shares)
            shares.Add(new FoundShare(share, share.IsTeam ? null : await people.FindAsync(share.Member, cancellationToken)));

        await db.HoldPeopleAsync(shares.Select(found => found.PersonId).OfType<long>().ToArray(), cancellationToken);
        foreach (FoundShare found in shares)
            await ShareAsync(arrival, found, cancellationToken);

        db.Portfolios.Add(arrival.Portfolio);
        await db.SaveChangesAsync(cancellationToken);
        await AddItemsAsync(arrival, fields.ReadIds(), cancellationToken);
    }

    /// <summary>Makes a user of a private portfolio who does not work on the owning team's projects a Portfolio member, and reports the editing or, for an Asana team, the access lost.</summary>
    private async Task ShareAsync(Arrival arrival, FoundShare found, CancellationToken cancellationToken)
    {
        (PortfolioFacts _, Portfolio portfolio, ImportReport report) = arrival;
        PortfolioShare share = found.Share;
        bool isPrivate = portfolio.Visibility == ItemVisibility.Private;
        if (share.IsTeam)
        {
            if ((isPrivate || share.CanEdit) && !await BecameAsync(share.Member, portfolio.TeamId, cancellationToken))
                report.Add(new ReportedLoss(isPrivate ? ImportReportKind.PortfolioTeamDropped : ImportReportKind.PortfolioEditingLost, share.Member.Name));

            return;
        }

        if (found.PersonId is { } personId)
        {
            if ((await teamRights.GetAsync(personId, portfolio.TeamId, cancellationToken)).Has(TeamRight.WorkOnProjects))
                return;

            if (isPrivate && portfolio.Members.All(member => member.PersonId != personId))
                portfolio.Members.Add(new PortfolioMember { PersonId = personId });
        }

        if (share.CanEdit)
            report.Add(new ReportedLoss(ImportReportKind.PortfolioEditingLost, share.Member.Name));
    }

    /// <summary>Whether most of the crawled projects of the Asana team <paramref name="asanaTeam" /> go to the team with <paramref name="teamId" />, or, when none goes to a team, that team's name matches best.</summary>
    private async Task<bool> BecameAsync(AsanaPerson asanaTeam, long teamId, CancellationToken cancellationToken)
    {
        string? name = asanaTeam.Name?.CutTo(AsanaImport.MAX_NAME_LENGTH);
        Dictionary<long, int> projectsByTeam = await db.ProjectMappings.Crawled().Where(row => row.TeamId != null && row.AsanaTeamName == name)
            .GroupBy(row => row.TeamId!.Value).Select(team => new { team.Key, Count = team.Count() }).ToDictionaryAsync(team => team.Key, team => team.Count, cancellationToken);
        return projectsByTeam.Count > 0
            ? projectsByTeam.KeyWithMost() == teamId
            : TeamNameMatch.Best(name, await db.Teams.AsNoTracking().ToListAsync(cancellationToken))?.Id == teamId;
    }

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

            if (facts.ItemRecords.TryGetValue(gid, out JsonObject? record))
            {
                foreach ((long fieldId, FieldAnswer answer) in FieldMap.AnswersIn(record, fields))
                {
                    PortfolioFieldValue value = new() { PortfolioFieldId = fieldId };
                    value.Set(answer);
                    item.Values.Add(value);
                }
            }

            db.PortfolioItems.Add(item);
        }
    }

    /// <summary>The ids of those of <paramref name="rows" /> made from the Asana records <paramref name="gids" />, by their Asana ids.</summary>
    private static Task<Dictionary<string, long>> IdsOfAsync<T>(IQueryable<T> rows, string[] gids, CancellationToken cancellationToken) where T : class, IImported, INamed =>
        rows.Where(row => gids.Contains(row.AsanaGid)).Select(row => new { row.Id, Gid = row.AsanaGid! }).ToDictionaryAsync(row => row.Gid, row => row.Id, cancellationToken);

    /// <summary>A portfolio being made, from what, and the report of what it loses.</summary>
    private readonly record struct Arrival(PortfolioFacts Facts, Portfolio Portfolio, ImportReport Report);

    /// <summary>A share of a portfolio with the id of the person it names; null for an Asana team and for someone Hasana does not know.</summary>
    private readonly record struct FoundShare(PortfolioShare Share, long? PersonId);
}
