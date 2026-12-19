using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Extensions;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class DeliverableKinds(HasanaDbContext db, IReviewTypes types, ICurrentSession session) : IDeliverableKinds
{
    public async Task<IReadOnlyList<DeliverableKind>> ReadOfferedAsync(TaskItem task, CancellationToken cancellationToken)
    {
        TypeOffering offering = await types.ReadKindOfferingAsync(task, session.RequirePersonId(), cancellationToken) ?? throw new InvalidOperationException("A kind is offered to a caller.");
        long[] teamIds = offering.SourceOf.Keys.ToArray();
        bool isGitHubConnected = await db.GitHubConnections.AnyAsync(cancellationToken);
        List<DeliverableKind> own = await db.DeliverableKinds.AsNoTracking()
            .Include(kind => kind.Team)
            .Where(kind => teamIds.Contains(kind.TeamId))
            .OrderBy(kind => kind.Team.Name).ThenBy(kind => kind.Name).ThenBy(kind => kind.Id)
            .ToListAsync(cancellationToken);
        return own.WithoutShadowed(await db.ReadTeamTreeAsync(cancellationToken))
            .Where(kind => kind.IsOffered && (isGitHubConnected || kind.Carries != DeliverableCarries.PullRequest))
            .ToList();
    }

    public async Task<DeliverableKind> RequireOfferedAsync(TaskItem task, long kindId, CancellationToken cancellationToken) =>
        (await ReadOfferedAsync(task, cancellationToken)).SingleOrDefault(kind => kind.Id == kindId) ?? throw new RefusedException(Refusal.UnknownDeliverableKind);
}
