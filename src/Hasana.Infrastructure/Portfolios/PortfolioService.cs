using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.People;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Portfolios;

internal sealed class PortfolioService(HasanaDbContext db, IVisibility visibility, ITeamRights teamRights, ICurrentSession session, ICurrentPerson currentPerson, IProjectHeadlines headlines, INoticeProducer notices, TimeProvider clock) : IPortfolioService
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
        if (!await db.Teams.AnyAsync(team => team.Id == teamId, cancellationToken))
            throw new RefusedException(Refusal.UnknownTeam);

        if (!await HasRightAsync(teamId, TeamRight.Lead, cancellationToken))
            throw new RefusedException(Refusal.PortfolioCreationNotAllowed);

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
        Portfolio portfolio = await RequireReadableAsync(db.Portfolios.AsNoTracking(), portfolioId, cancellationToken);
        List<Person> members = await db.PortfolioMembers.AsNoTracking().Where(member => member.PortfolioId == portfolioId)
            .OrderBy(member => member.Person.Name).ThenBy(member => member.PersonId).Select(member => member.Person).ToListAsync(cancellationToken);
        IQueryable<PortfolioItem> items = db.PortfolioItems.Where(item => item.PortfolioId == portfolioId);
        IQueryable<Project> listed = db.Projects.Where(scope.Projects).Where(project => items.Any(item => item.ProjectId == project.Id))
            .OrderBy(project => items.Where(item => item.ProjectId == project.Id).Select(item => item.Id).First());
        IReadOnlyList<HeadlinedProject> rows = await headlines.ReadAsync(listed, cancellationToken);
        return PortfolioDetail.From(portfolio, new PortfolioReadout(await HasRightAsync(portfolio.TeamId, TeamRight.WorkOnProjects, cancellationToken),
            await MayDeleteAsync(portfolio, cancellationToken), members.Select(PersonSummary.From).ToList(),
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
            Portfolio portfolio = await RequireReadableAsync(db.Portfolios.Include(item => item.Items).Include(item => item.Members), portfolioId, cancellationToken);
            if (!await MayDeleteAsync(portfolio, cancellationToken))
                throw new RefusedException(Refusal.PortfolioDeletionNotAllowed);

            db.Portfolios.Remove(portfolio);
            await db.SaveChangesAsync(cancellationToken);
        });

    /// <summary>Runs <paramref name="change" /> on the portfolio while holding its row, then saves; refuses unless the caller may read it and works on the owning team's projects.</summary>
    private Task ChangeAsync(long portfolioId, Func<Portfolio, Task> change, CancellationToken cancellationToken) =>
        db.ChangeHoldingPortfolioAsync(portfolioId, async () =>
        {
            Portfolio portfolio = await RequireReadableAsync(db.Portfolios, portfolioId, cancellationToken);
            if (!await HasRightAsync(portfolio.TeamId, TeamRight.WorkOnProjects, cancellationToken))
                throw new RefusedException(Refusal.PortfolioChangeNotAllowed);

            await change(portfolio);
            await db.SaveChangesAsync(cancellationToken);
        });

    private async Task<Portfolio> RequireReadableAsync(IQueryable<Portfolio> portfolios, long portfolioId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await portfolios.Include(portfolio => portfolio.Team).Where(scope.Portfolios).SingleOrDefaultAsync(portfolio => portfolio.Id == portfolioId, cancellationToken)
               ?? throw new RefusedException(Refusal.UnknownPortfolio);
    }

    private async Task<bool> MayDeleteAsync(Portfolio portfolio, CancellationToken cancellationToken) =>
        await currentPerson.IsWorkspaceAdminAsync(cancellationToken) || await HasRightAsync(portfolio.TeamId, TeamRight.Lead, cancellationToken);

    private async Task<bool> HasRightAsync(long teamId, TeamRight right, CancellationToken cancellationToken) =>
        (await teamRights.GetAsync(session.RequirePersonId(), teamId, cancellationToken)).Has(right);
}
