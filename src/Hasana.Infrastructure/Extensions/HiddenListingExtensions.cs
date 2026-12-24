using Hasana.Application.AccessRequests;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Finds the listings a reader may not read.</summary>
internal static class HiddenListingExtensions
{
    /// <summary>Those of <paramref name="listings" /> whose project or portfolio <paramref name="scope" /> may not read.</summary>
    public static IQueryable<HiddenListing> HiddenAmong(this HasanaDbContext db, IQueryable<HiddenListing> listings, ReadScope scope)
    {
        IQueryable<Project> projects = db.Projects.Where(scope.Projects);
        IQueryable<Portfolio> portfolios = db.Portfolios.Where(scope.Portfolios);
        return listings.Where(listing => (listing.ProjectId != null && !projects.Any(project => project.Id == listing.ProjectId))
                                         || (listing.PortfolioId != null && !portfolios.Any(portfolio => portfolio.Id == listing.PortfolioId)));
    }
}
