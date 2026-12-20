using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.People;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.AccessRequests;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Portfolios;

internal sealed class PortfolioService(HasanaDbContext db, IVisibility visibility, IPortfolioAccess access, IProjectHeadlines headlines, INoticeProducer notices, IItemMembers members, IAccessRequestSettling accessRequests, TimeProvider clock) : IPortfolioService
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
        IQueryable<Project> listed = db.Projects.Where(scope.Projects).Where(project => items.Any(item => item.ProjectId == project.Id))
            .OrderBy(project => items.Where(item => item.ProjectId == project.Id).Select(item => item.Id).First());
        IReadOnlyList<HeadlinedProject> rows = await headlines.ReadAsync(listed, cancellationToken);
        return PortfolioDetail.From(portfolio, new PortfolioReadout(await access.CanChangeAsync(portfolio.TeamId, cancellationToken),
            await access.CanDeleteAsync(portfolio.TeamId, cancellationToken), members.Select(PersonSummary.From).ToList(),
            rows.Select(row => PortfolioProjectRow.From(row.Project, row.Headline)).ToList()));
    }

    public Task ChangeItemsAsync(PortfolioItemsForm form, CancellationToken cancellationToken) =>
        ChangeAsync(form.PortfolioId, async portfolio =>
        {
            List<long> added = form.AddedProjectIds.Distinct().ToList();
            List<long> removed = form.RemovedProjectIds.Distinct().Except(added).ToList();
            List<long> named = added.Concat(removed).ToList();
            ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
            if (await db.Projects.Where(scope.Projects).CountAsync(project => named.Contains(project.Id), cancellationToken) != named.Count)
                throw new RefusedException(Refusal.UnknownProject);

            List<PortfolioItem> listed = await db.PortfolioItems.Where(item => item.PortfolioId == portfolio.Id && named.Contains(item.ProjectId)).ToListAsync(cancellationToken);
            db.PortfolioItems.RemoveRange(listed.Where(item => removed.Contains(item.ProjectId)));
            db.PortfolioItems.AddRange(added.Where(projectId => listed.All(item => item.ProjectId != projectId))
                .Select(projectId => new PortfolioItem { PortfolioId = portfolio.Id, ProjectId = projectId }));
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
        await ChangeAsync(form.PortfolioId, async portfolio =>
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
        await ChangeAsync(form.PortfolioId, async portfolio =>
        {
            if (!await db.People.AnyAsync(person => person.Id == personId && person.DeactivatedAt == null, cancellationToken))
                throw new RefusedException(Refusal.UnknownPerson);

            if (await members.AddToPortfolioAsync(portfolio.Id, personId, cancellationToken))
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

            await accessRequests.SettleItemAsync(AccessItem.OfPortfolio(portfolioId), cancellationToken);
            db.Portfolios.Remove(await ReadWithItemsAsync(portfolioId, cancellationToken));
            await db.SaveChangesAsync(cancellationToken);
        });

    /// <summary>The portfolio with <paramref name="portfolioId" />, tracked with its items, whose deletion beside it reaches the Overviews of the projects they list.</summary>
    private Task<Portfolio> ReadWithItemsAsync(long portfolioId, CancellationToken cancellationToken) =>
        db.Portfolios.Include(portfolio => portfolio.Items).SingleAsync(portfolio => portfolio.Id == portfolioId, cancellationToken);

    /// <summary>Runs <paramref name="change" /> on the portfolio while holding its row, then saves; refuses as <see cref="IPortfolioAccess.RequireChangeAsync" /> does.</summary>
    private Task ChangeAsync(long portfolioId, Func<Portfolio, Task> change, CancellationToken cancellationToken) =>
        db.ChangeHoldingPortfolioAsync(portfolioId, async () =>
        {
            await change(await access.RequireChangeAsync(portfolioId, cancellationToken));
            await db.SaveChangesAsync(cancellationToken);
        });
}
