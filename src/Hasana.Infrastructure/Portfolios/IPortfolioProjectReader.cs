using Hasana.Application.Portfolios;
using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Portfolios;

/// <summary>Reads what a portfolio's table shows of the projects it lists.</summary>
internal interface IPortfolioProjectReader
{
    /// <summary>
    ///     Each of <paramref name="projects" />, with its team, its headline and what the table's columns say of it, counting only tasks the caller may read, in the
    ///     order <paramref name="projects" /> gives.
    /// </summary>
    Task<IReadOnlyList<PortfolioProjectReadout>> ReadAsync(IQueryable<Project> projects, CancellationToken cancellationToken);
}
