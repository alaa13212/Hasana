using Hasana.Domain.AccessRequests;

namespace Hasana.Infrastructure.AccessRequests;

/// <summary>
///     Makes people Project members, Portfolio members or Goal members, which lets them read the item, unless they are one, and closes their open Access request for it as no
///     longer needed. Each step tells whether the person was added.
/// </summary>
internal interface IItemMembers
{
    /// <summary>Adds the person with <paramref name="personId" /> as a member of <paramref name="item" />.</summary>
    Task<bool> AddAsync(AccessItem item, long personId, CancellationToken cancellationToken);

    /// <summary>Adds the person with <paramref name="personId" /> as a Project member of the project with <paramref name="projectId" />.</summary>
    Task<bool> AddToProjectAsync(long projectId, long personId, CancellationToken cancellationToken);

    /// <summary>Adds the person with <paramref name="personId" /> as a Portfolio member of the portfolio with <paramref name="portfolioId" />.</summary>
    Task<bool> AddToPortfolioAsync(long portfolioId, long personId, CancellationToken cancellationToken);

    /// <summary>Adds the person with <paramref name="personId" /> as a Goal member of the goal with <paramref name="goalId" />.</summary>
    Task<bool> AddToGoalAsync(long goalId, long personId, CancellationToken cancellationToken);
}
