using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Projects;

namespace Hasana.Infrastructure.ProjectTemplates;

internal sealed class ReviewRuleReach(HasanaDbContext db, IProjectAccess access) : IReviewRuleReach
{
    public async Task<bool> CanCarryAsync(long fromTeamId, long toTeamId, CancellationToken cancellationToken) =>
        (await db.ReadTeamTreeAsync(cancellationToken)).IsSameOrBelow(toTeamId, fromTeamId) || await access.CanLeadAsync(toTeamId, cancellationToken);
}
