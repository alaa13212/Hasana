using Hasana.Application.Goals;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Goals;
using Hasana.Domain.People;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.AccessRequests;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Goals;
using Hasana.Infrastructure.Inbox;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Portfolios;

internal sealed class PortfolioService(HasanaDbContext db, IVisibility visibility, IPortfolioAccess access, IPortfolioTree tree, IPortfolioProjectReader projectReader, IPortfolioFieldReader fieldReader, IConnectedGoalReader goals, INoticeProducer notices, IItemMembers members, IAccessRequestSettling accessRequests, TimeProvider clock) : IPortfolioService
{
    public async Task<IReadOnlyList<PortfolioSummary>> GetPortfoliosAsync(CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<Portfolio> readable = await db.Portfolios.AsNoTracking().Include(portfolio => portfolio.Team).Where(scope.Portfolios)
            .OrderBy(portfolio => portfolio.Name).ThenBy(portfolio => portfolio.Id).ToListAsync(cancellationToken);
        IQueryable<Project> projects = db.Projects.Where(scope.Projects);
        Dictionary<long, int> counts = await db.PortfolioItems
            .Where(item => item.ProjectId != null && projects.Any(project => project.Id == item.ProjectId))
            .GroupBy(item => item.PortfolioId)
            .Select(items => new { PortfolioId = items.Key, Count = items.Count() })
            .ToDictionaryAsync(listed => listed.PortfolioId, listed => listed.Count, cancellationToken);
        return readable.Select(portfolio => PortfolioSummary.From(portfolio, counts.GetValueOrDefault(portfolio.Id))).ToList();
    }

    public async Task<long> CreatePortfolioAsync(NewPortfolioForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long teamId = form.TeamId!.Value;
        await access.RequireCreateAsync(teamId, cancellationToken);
        List<long> memberIds = form.MemberIds.Distinct().ToList();
        if (await db.People.CountAsync(person => memberIds.Contains(person.Id) && person.DeactivatedAt == null, cancellationToken) != memberIds.Count)
            throw new RefusedException(Refusal.UnknownPerson);

        Portfolio portfolio = new() { Name = form.Name.Trim(), TeamId = teamId, Visibility = form.Visibility, CreatedAt = clock.GetUtcNow() };
        portfolio.Members.AddRange(memberIds.Select(personId => new PortfolioMember { PersonId = personId }));
        await db.ChangeTogetherAsync(async () =>
        {
            db.Portfolios.Add(portfolio);
            await db.SaveChangesAsync(cancellationToken);
            if (memberIds.Count > 0)
                await notices.ProduceAddedToPortfolioAsync(portfolio.Id, memberIds, cancellationToken);

            await db.SaveChangesAsync(cancellationToken);
        });
        return portfolio.Id;
    }

    public async Task<PortfolioDetail> GetPortfolioAsync(long portfolioId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        Portfolio portfolio = await access.RequireReadAsync(portfolioId, cancellationToken);
        List<Person> people = await db.PortfolioMembers.AsNoTracking().Where(member => member.PortfolioId == portfolioId)
            .OrderBy(member => member.Person.Name).ThenBy(member => member.PersonId).Select(member => member.Person).ToListAsync(cancellationToken);
        IReadOnlyList<PortfolioFieldSummary> fields = await fieldReader.ReadAsync(portfolioId, cancellationToken);
        IQueryable<PortfolioItem> items = db.PortfolioItems.Where(item => item.PortfolioId == portfolioId);
        List<PortfolioItem> listed = await items.AsNoTracking().Include(item => item.Values).ToListAsync(cancellationToken);
        IQueryable<Project> projects = db.Projects.Where(scope.Projects).Where(project => items.Any(item => item.ProjectId == project.Id))
            .OrderBy(project => items.Where(item => item.ProjectId == project.Id).Select(item => item.Id).First());
        IReadOnlyList<PortfolioProjectReadout> read = await projectReader.ReadAsync(projects, cancellationToken);
        IReadOnlyList<NestedPortfolioReadout> nested = await tree.ReadNestedAsync(portfolioId, cancellationToken);
        int hiddenCount = await access.HiddenItemsOf(portfolioId, scope).CountAsync(cancellationToken);

        ILookup<GoalItem, GoalSummary> goalsOf = await goals.ReadListedInAsync(portfolioId, cancellationToken);

        return PortfolioDetail.From(portfolio, new PortfolioReadout(await access.CanChangeAsync(portfolio.TeamId, cancellationToken),
            await access.CanDeleteAsync(portfolio.TeamId, cancellationToken), people.Select(PersonSummary.From).ToList(),
            nested.Join(listed, readout => readout.Portfolio.Id, item => item.NestedPortfolioId, (readout, item) => NestedPortfolioRow.From(new PortfolioListing(item, goalsOf[new GoalItem(GoalItemKind.Portfolio, readout.Portfolio.Id)].ToList()), readout)).ToList(),
            read.Join(listed, readout => readout.Project.Id, item => item.ProjectId, (readout, item) => PortfolioProjectRow.From(new PortfolioListing(item, goalsOf[new GoalItem(GoalItemKind.Project, readout.Project.Id)].ToList()), readout)).ToList(),
            hiddenCount, fields, await goals.ReadAsync(new GoalItem(GoalItemKind.Portfolio, portfolioId), cancellationToken)));
    }

    public async Task<PortfolioSummary> GetPortfolioSummaryAsync(long portfolioId, CancellationToken cancellationToken) =>
        PortfolioSummary.From(await access.RequireReadAsync(portfolioId, cancellationToken));

    public Task ChangeItemsAsync(PortfolioItemsForm form, CancellationToken cancellationToken) =>
        access.ChangeAsync(form.PortfolioId, async portfolio =>
        {
            ItemChange projects = ItemChange.Of(form.AddedProjectIds, form.RemovedProjectIds);
            ItemChange portfolios = ItemChange.Of(form.AddedPortfolioIds, form.RemovedPortfolioIds);
            ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
            if (await db.Projects.Where(scope.Projects).CountAsync(project => projects.Named.Contains(project.Id), cancellationToken) != projects.Named.Count)
                throw new RefusedException(Refusal.UnknownProject);

            if (await db.Portfolios.Where(scope.Portfolios).CountAsync(nested => portfolios.Named.Contains(nested.Id), cancellationToken) != portfolios.Named.Count)
                throw new RefusedException(Refusal.UnknownPortfolio);

            List<PortfolioItem> listed = await db.PortfolioItems.Where(item => item.PortfolioId == portfolio.Id
                                                                               && ((item.ProjectId != null && projects.Named.Contains(item.ProjectId.Value))
                                                                                   || (item.NestedPortfolioId != null && portfolios.Named.Contains(item.NestedPortfolioId.Value))))
                .ToListAsync(cancellationToken);
            db.PortfolioItems.RemoveRange(listed.Where(item => item.ProjectId is { } projectId ? projects.Removed.Contains(projectId) : portfolios.Removed.Contains(item.NestedPortfolioId!.Value)));
            db.PortfolioItems.AddRange(projects.Added.Where(projectId => listed.All(item => item.ProjectId != projectId))
                .Select(projectId => new PortfolioItem { PortfolioId = portfolio.Id, ProjectId = projectId }));
            List<long> nestedIds = portfolios.Added.Where(nestedId => listed.All(item => item.NestedPortfolioId != nestedId)).ToList();
            if (nestedIds.Count > 0)
                await db.HoldPortfolioNestingAsync(cancellationToken);

            foreach (long nestedId in nestedIds)
            {
                if (await tree.WouldCycleAsync(portfolio.Id, nestedId, cancellationToken))
                    throw new RefusedException(Refusal.PortfolioCycle);

                db.PortfolioItems.Add(new PortfolioItem { PortfolioId = portfolio.Id, NestedPortfolioId = nestedId });
            }
        }, cancellationToken);

    public async Task RenameAsync(PortfolioNameForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.ChangeAsync(form.PortfolioId, portfolio =>
        {
            portfolio.Name = form.Name.Trim();
            return Task.CompletedTask;
        }, cancellationToken);
    }

    public async Task SetColumnShownAsync(PortfolioColumnForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.ChangeAsync(form.PortfolioId, portfolio =>
        {
            portfolio.SetColumnShown(form.Column, form.IsShown);
            return Task.CompletedTask;
        }, cancellationToken);
    }

    public async Task SetVisibilityAsync(PortfolioVisibilityForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.ChangeAsync(form.PortfolioId, async portfolio =>
        {
            portfolio.Visibility = form.Visibility;
            if (form.Visibility == ItemVisibility.Public)
                await accessRequests.SettleItemAsync(AccessItem.OfPortfolio(portfolio.Id), cancellationToken);
        }, cancellationToken);
    }

    public async Task AddMemberAsync(PortfolioMemberForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long personId = form.PersonId!.Value;
        await access.ChangeAsync(form.PortfolioId, async portfolio =>
        {
            if (!await db.People.AnyAsync(person => person.Id == personId && person.DeactivatedAt == null, cancellationToken))
                throw new RefusedException(Refusal.UnknownPerson);

            if (await members.AddToPortfolioAsync(portfolio.Id, personId, cancellationToken))
                await notices.ProduceAddedToPortfolioAsync(portfolio.Id, [personId], cancellationToken);
        }, cancellationToken);
    }

    public async Task RemoveMemberAsync(PortfolioMemberForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long personId = form.PersonId!.Value;
        await access.ChangeAsync(form.PortfolioId, async portfolio =>
            db.PortfolioMembers.RemoveRange(await db.PortfolioMembers.Where(member => member.PortfolioId == portfolio.Id && member.PersonId == personId).ToListAsync(cancellationToken)),
            cancellationToken);
    }

    public Task DeletePortfolioAsync(long portfolioId, CancellationToken cancellationToken) =>
        db.ChangeHoldingPortfolioAsync(portfolioId, async () =>
        {
            Portfolio readable = await access.RequireReadAsync(portfolioId, cancellationToken);
            if (!await access.CanDeleteAsync(readable.TeamId, cancellationToken))
                throw new RefusedException(Refusal.PortfolioDeleteNotAllowed);

            await accessRequests.SettleItemAsync(AccessItem.OfPortfolio(portfolioId), cancellationToken);
            db.Portfolios.Remove(await ReadWithItemsAsync(portfolioId, cancellationToken));
            await db.SaveChangesAsync(cancellationToken);
        });

    /// <summary>
    ///     The portfolio with <paramref name="portfolioId" />, tracked with its items, the items listing it and its connections to goals, whose deletion beside it
    ///     reaches the Overviews of the projects it lists and the pages of the portfolios and goals listing it.
    /// </summary>
    private async Task<Portfolio> ReadWithItemsAsync(long portfolioId, CancellationToken cancellationToken)
    {
        await db.GoalConnections.Where(connection => connection.PortfolioId == portfolioId).LoadAsync(cancellationToken);
        return await db.Portfolios.Include(portfolio => portfolio.Items).Include(portfolio => portfolio.Listings).SingleAsync(portfolio => portfolio.Id == portfolioId, cancellationToken);
    }

    /// <summary>The ids of the items of one kind a change adds and removes, an id both added and removed being added.</summary>
    private sealed record ItemChange(IReadOnlyList<long> Added, IReadOnlyList<long> Removed)
    {
        /// <summary>Every id the change names.</summary>
        public IReadOnlyList<long> Named { get; } = [.. Added, .. Removed];

        /// <summary>The change adding <paramref name="added" /> and removing <paramref name="removed" />, each once.</summary>
        public static ItemChange Of(IReadOnlyList<long> added, IReadOnlyList<long> removed)
        {
            List<long> distinctAdded = added.Distinct().ToList();
            return new ItemChange(distinctAdded, removed.Distinct().Except(distinctAdded).ToList());
        }
    }
}
