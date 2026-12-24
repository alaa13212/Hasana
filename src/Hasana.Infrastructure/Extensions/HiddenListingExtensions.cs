using Hasana.Application.AccessRequests;
using Hasana.Domain.Goals;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Finds the listings a reader may not read.</summary>
internal static class HiddenListingExtensions
{
    /// <summary>Those of <paramref name="listings" /> whose project, portfolio or goal <paramref name="scope" /> may not read.</summary>
    public static IQueryable<HiddenListing> HiddenAmong(this HasanaDbContext db, IQueryable<HiddenListing> listings, ReadScope scope)
    {
        IQueryable<Project> projects = db.Projects.Where(scope.Projects);
        IQueryable<Portfolio> portfolios = db.Portfolios.Where(scope.Portfolios);
        IQueryable<Goal> goals = db.Goals.Where(scope.Goals);
        return listings.Where(listing => (listing.ProjectId != null && !projects.Any(project => project.Id == listing.ProjectId))
                                         || (listing.PortfolioId != null && !portfolios.Any(portfolio => portfolio.Id == listing.PortfolioId))
                                         || (listing.GoalId != null && !goals.Any(goal => goal.Id == listing.GoalId)));
    }
}
