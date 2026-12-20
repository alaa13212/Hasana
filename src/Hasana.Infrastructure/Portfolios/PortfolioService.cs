using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.People;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Portfolios;

internal sealed class PortfolioService(HasanaDbContext db, IVisibility visibility, IPortfolioAccess access, IPortfolioTree tree, IProjectHeadlines headlines, INoticeProducer notices, TimeProvider clock) : IPortfolioService
{
    public async Task<IReadOnlyList<PortfolioSummary>> GetPortfoliosAsync(CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<Portfolio> readable = await db.Portfolios.AsNoTracking().Include(portfolio => portfolio.Team).Where(scope.Portfolios)
            .OrderBy(portfolio => portfolio.Name).ThenBy(portfolio => portfolio.Id).ToListAsync(cancellationToken);
        return readable.Select(PortfolioSummary.From).ToList();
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
            foreach (long memberId in memberIds)
                await notices.ProduceAddedToPortfolioAsync(portfolio.Id, memberId, cancellationToken);

            await db.SaveChangesAsync(cancellationToken);
        });
        return portfolio.Id;
    }

    public async Task<PortfolioDetail> GetPortfolioAsync(long portfolioId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        Portfolio portfolio = await access.RequireReadAsync(portfolioId, cancellationToken);
        List<Person> members = await db.PortfolioMembers.AsNoTracking().Where(member => member.PortfolioId == portfolioId)
            .OrderBy(member => member.Person.Name).ThenBy(member => member.PersonId).Select(member => member.Person).ToListAsync(cancellationToken);
        IQueryable<PortfolioItem> items = db.PortfolioItems.Where(item => item.PortfolioId == portfolioId);
        IQueryable<Project> readableProjects = db.Projects.Where(scope.Projects);
        IQueryable<Portfolio> readablePortfolios = db.Portfolios.Where(scope.Portfolios);
        List<Portfolio> nested = await readablePortfolios.AsNoTracking().Include(nestedPortfolio => nestedPortfolio.Team)
            .Where(nestedPortfolio => items.Any(item => item.NestedPortfolioId == nestedPortfolio.Id))
            .OrderBy(nestedPortfolio => items.Where(item => item.NestedPortfolioId == nestedPortfolio.Id).Select(item => item.Id).First()).ToListAsync(cancellationToken);
        IQueryable<Project> listed = readableProjects.Where(project => items.Any(item => item.ProjectId == project.Id))
            .OrderBy(project => items.Where(item => item.ProjectId == project.Id).Select(item => item.Id).First());
        IReadOnlyList<HeadlinedProject> rows = await headlines.ReadAsync(listed, cancellationToken);
        int hiddenCount = await items.CountAsync(item => item.ProjectId != null
            ? !readableProjects.Any(project => project.Id == item.ProjectId)
            : !readablePortfolios.Any(nestedPortfolio => nestedPortfolio.Id == item.NestedPortfolioId), cancellationToken);
        List<NestedPortfolioRow> nestedRows = new(nested.Count);
        foreach (Portfolio nestedPortfolio in nested)
            nestedRows.Add(NestedPortfolioRow.From(nestedPortfolio, await tree.RollUpAsync(nestedPortfolio.Id, cancellationToken)));

        return PortfolioDetail.From(portfolio, new PortfolioReadout(await access.CanChangeAsync(portfolio.TeamId, cancellationToken),
            await access.CanDeleteAsync(portfolio.TeamId, cancellationToken), members.Select(PersonSummary.From).ToList(),
            nestedRows,
            rows.Select(row => PortfolioProjectRow.From(row.Project, row.Headline)).ToList(), hiddenCount));
    }

    public Task ChangeItemsAsync(PortfolioItemsForm form, CancellationToken cancellationToken) =>
        ChangeAsync(form.PortfolioId, async portfolio =>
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
            foreach (long nestedId in portfolios.Added.Where(nestedId => listed.All(item => item.NestedPortfolioId != nestedId)))
            {
                if (await tree.WouldCircleAsync(portfolio.Id, nestedId, cancellationToken))
                    throw new RefusedException(Refusal.PortfolioCycle);

                db.PortfolioItems.Add(new PortfolioItem { PortfolioId = portfolio.Id, NestedPortfolioId = nestedId });
            }
        }, cancellationToken);

    public async Task RenameAsync(PortfolioNameForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await ChangeAsync(form.PortfolioId, portfolio =>
        {
            portfolio.Name = form.Name.Trim();
            return Task.CompletedTask;
        }, cancellationToken);
    }

    public async Task SetVisibilityAsync(PortfolioVisibilityForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await ChangeAsync(form.PortfolioId, portfolio =>
        {
            portfolio.Visibility = form.Visibility;
            return Task.CompletedTask;
        }, cancellationToken);
    }

    public async Task AddMemberAsync(PortfolioMemberForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long personId = form.PersonId!.Value;
        await ChangeAsync(form.PortfolioId, async portfolio =>
        {
            if (!await db.People.AnyAsync(person => person.Id == personId && person.DeactivatedAt == null, cancellationToken))
                throw new RefusedException(Refusal.UnknownPerson);

            if (await db.PortfolioMembers.AnyAsync(member => member.PortfolioId == portfolio.Id && member.PersonId == personId, cancellationToken))
                return;

            db.PortfolioMembers.Add(new PortfolioMember { PortfolioId = portfolio.Id, PersonId = personId });
            await notices.ProduceAddedToPortfolioAsync(portfolio.Id, personId, cancellationToken);
        }, cancellationToken);
    }

    public async Task RemoveMemberAsync(PortfolioMemberForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long personId = form.PersonId!.Value;
        await ChangeAsync(form.PortfolioId, async portfolio =>
            db.PortfolioMembers.RemoveRange(await db.PortfolioMembers.Where(member => member.PortfolioId == portfolio.Id && member.PersonId == personId).ToListAsync(cancellationToken)),
            cancellationToken);
    }

    public Task DeletePortfolioAsync(long portfolioId, CancellationToken cancellationToken) =>
        db.ChangeHoldingPortfolioAsync(portfolioId, async () =>
        {
            Portfolio readable = await access.RequireReadAsync(portfolioId, cancellationToken);
            if (!await access.CanDeleteAsync(readable.TeamId, cancellationToken))
                throw new RefusedException(Refusal.PortfolioDeleteNotAllowed);

            db.Portfolios.Remove(await ReadWithItemsAsync(portfolioId, cancellationToken));
            await db.SaveChangesAsync(cancellationToken);
        });

    /// <summary>
    ///     The portfolio with <paramref name="portfolioId" />, tracked with its items and the items listing it, whose deletion beside it reaches the Overviews of the
    ///     projects it lists and the pages of the portfolios listing it.
    /// </summary>
    private Task<Portfolio> ReadWithItemsAsync(long portfolioId, CancellationToken cancellationToken) =>
        db.Portfolios.Include(portfolio => portfolio.Items).Include(portfolio => portfolio.Listings).SingleAsync(portfolio => portfolio.Id == portfolioId, cancellationToken);

    /// <summary>Runs <paramref name="change" /> on the portfolio while holding its row, then saves; refuses as <see cref="IPortfolioAccess.RequireChangeAsync" /> does.</summary>
    private Task ChangeAsync(long portfolioId, Func<Portfolio, Task> change, CancellationToken cancellationToken) =>
        db.ChangeHoldingPortfolioAsync(portfolioId, async () =>
        {
            await change(await access.RequireChangeAsync(portfolioId, cancellationToken));
            await db.SaveChangesAsync(cancellationToken);
        });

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
