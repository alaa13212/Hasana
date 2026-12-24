using System.Linq.Expressions;
using Hasana.Application.Reports;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Reports;
using Hasana.Domain.Search;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reports;

internal sealed class ReportListService(HasanaDbContext db, ICurrentSession session, IVisibility visibility) : IReportListService
{
    public async Task<ReportList> GetAsync(CancellationToken cancellationToken)
    {
        OpenableWork openable = await ReadOpenableAsync(cancellationToken);
        long callerId = session.RequirePersonId();
        IReadOnlyCollection<long> workedTeamIds = openable.WorkedTeamIds;
        IReadOnlyCollection<long> ownTeamIds = openable.OwnTeamIds;
        IQueryable<Project> pinned = openable.Projects.Where(project => db.ProjectPins.Any(pin => pin.PersonId == callerId && pin.ProjectId == project.Id));
        IQueryable<OpenedReport> opened = db.OpenedReports.Where(report => report.PersonId == callerId
                                                                           && (openable.Teams.Any(team => team.Id == report.TeamId)
                                                                               || openable.Projects.Any(project => project.Id == report.ProjectId)
                                                                               || openable.Portfolios.Any(portfolio => portfolio.Id == report.PortfolioId)));
        return new ReportList(
            await db.Teams.Where(team => workedTeamIds.Contains(team.Id)).OrderBy(team => team.Name).ThenBy(team => team.Id).Select(ReportLink.FROM_TEAM).ToListAsync(cancellationToken),
            await pinned.OrderBy(project => project.Name).ThenBy(project => project.Id).Select(ReportLink.FROM_PROJECT).ToListAsync(cancellationToken),
            await openable.Portfolios.Where(portfolio => ownTeamIds.Contains(portfolio.TeamId)).OrderBy(portfolio => portfolio.Name).ThenBy(portfolio => portfolio.Id)
                .Select(ReportLink.FROM_PORTFOLIO).ToListAsync(cancellationToken),
            await opened.OrderByDescending(report => report.OpenedAt).ThenByDescending(report => report.Id).Take(ReportList.MAX_OPENED).Select(ReportLink.FROM_OPENED).ToListAsync(cancellationToken));
    }

    public async Task<IReadOnlyList<ReportLink>> FindAsync(FindReportForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        OpenableWork openable = await ReadOpenableAsync(cancellationToken);
        IReadOnlyList<SearchTerm> terms = SearchFolding.Terms(form.Text);
        return
        [
            .. (await FirstAsync(openable.Teams, ReportLink.FROM_TEAM)).Concat(await FirstAsync(openable.Projects, ReportLink.FROM_PROJECT))
                .Concat(await FirstAsync(openable.Portfolios, ReportLink.FROM_PORTFOLIO))
                .OrderBy(link => link.Name, StringComparer.CurrentCultureIgnoreCase).Take(FindReportForm.MAX_COUNT),
        ];

        Task<List<ReportLink>> FirstAsync<T>(IQueryable<T> rows, Expression<Func<T, ReportLink>> link) where T : class, INamed, ISearchable =>
            rows.NamedWith(terms).Take(FindReportForm.MAX_COUNT).Select(link).ToListAsync(cancellationToken);
    }

    /// <summary>What has a Report the caller may open.</summary>
    private async Task<OpenableWork> ReadOpenableAsync(CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        WorkspaceStanding standing = await db.ReadStandingAsync(session.RequirePersonId(), cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        long[] openTeamIds = TeamsWith(TeamRight.SeeWorkload);
        long[] workedTeamIds = TeamsWith(TeamRight.WorkOnProjects);
        return new OpenableWork(db.Teams.Where(team => openTeamIds.Contains(team.Id)), db.Projects.Where(scope.Projects), db.Portfolios.Where(scope.Portfolios),
            workedTeamIds, workedTeamIds.Union(standing.Roles.Keys).ToList());

        long[] TeamsWith(TeamRight right) => tree.TeamIds.Where(id => tree.RightsIn(id, standing).Has(right)).ToArray();
    }

    /// <summary>
    ///     The teams, projects and portfolios whose Report a person may open, the ids of the teams they are a member of, lead or dispatch for, from above
    ///     too, and those ids with the ones of the teams they are a guest of.
    /// </summary>
    private sealed record OpenableWork(
        IQueryable<Team> Teams, IQueryable<Project> Projects, IQueryable<Portfolio> Portfolios, IReadOnlyCollection<long> WorkedTeamIds, IReadOnlyCollection<long> OwnTeamIds);
}
