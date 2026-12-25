using Hasana.Application.AccessRequests;
using Hasana.Application.Portfolios;
using Hasana.Application.Refusals;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Portfolios;

/// <summary>What the caller may do to portfolios: read them, create one for a team, change one and delete one.</summary>
internal interface IPortfolioAccess
{
    /// <summary>The portfolio with <paramref name="portfolioId" /> and its team, untracked; refuses with <see cref="Refusal.UnknownPortfolio" /> unless the caller may read it.</summary>
    Task<Portfolio> RequireReadAsync(long portfolioId, CancellationToken cancellationToken);

    /// <summary>
    ///     The portfolio with <paramref name="portfolioId" />, tracked for a change; refuses as <see cref="RequireReadAsync" /> does and with
    ///     <see cref="Refusal.PortfolioChangeNotAllowed" /> unless <see cref="CanChangeAsync" />.
    /// </summary>
    Task<Portfolio> RequireChangeAsync(long portfolioId, CancellationToken cancellationToken);

    /// <summary>
    ///     Runs <paramref name="change" /> on the portfolio with <paramref name="portfolioId" />, tracked, while holding its row, then saves; refuses as
    ///     <see cref="RequireChangeAsync" /> does.
    /// </summary>
    Task ChangeAsync(long portfolioId, Func<Portfolio, Task> change, CancellationToken cancellationToken);

    /// <summary>Refuses with <see cref="Refusal.UnknownTeam" />, with <see cref="Refusal.TeamRetired" /> and with <see cref="Refusal.PortfolioCreationNotAllowed" /> unless the caller leads the team with <paramref name="teamId" /> or a team above it.</summary>
    Task RequireCreateAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>Whether the caller may change a portfolio the team with <paramref name="teamId" /> owns: they work on that team's projects.</summary>
    Task<bool> CanChangeAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>Those of <paramref name="teamIds" /> whose portfolios the caller may change, as <see cref="CanChangeAsync" /> says.</summary>
    Task<IReadOnlySet<long>> ChangeableAmongAsync(IEnumerable<long> teamIds, CancellationToken cancellationToken);

    /// <summary>Whether the caller may delete a portfolio the team with <paramref name="teamId" /> owns, as they may delete one of its projects.</summary>
    Task<bool> CanDeleteAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>The portfolios listing the project with <paramref name="projectId" /> that the caller may read, by name.</summary>
    Task<IReadOnlyList<PortfolioSummary>> ReadListingAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>The items the portfolio with <paramref name="portfolioId" /> lists itself, projects and nested portfolios, that <paramref name="scope" /> may not read.</summary>
    IQueryable<HiddenListing> HiddenItemsOf(long portfolioId, ReadScope scope);
}
