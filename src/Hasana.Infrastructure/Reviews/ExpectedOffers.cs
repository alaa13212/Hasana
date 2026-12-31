using Hasana.Application.People;
using Hasana.Application.Reviews;
using Hasana.Application.SignIn;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class ExpectedOffers(HasanaDbContext db, IDeliverableKinds kinds, ITaskReviewers reviewers, ICurrentSession session) : IExpectedOffers
{
    public async Task<ExpectedOfferReadout> ReadAsync(ExpectedOfferPlace place, CancellationToken cancellationToken) =>
        new(await kinds.ReadOfferedAsync(place.TeamId, cancellationToken), await ReadApproversAsync(place, cancellationToken), await db.ReadTeamsInUseAsync(cancellationToken));

    private async Task<IReadOnlyList<PersonSummary>> ReadApproversAsync(ExpectedOfferPlace place, CancellationToken cancellationToken)
    {
        long callerId = session.RequirePersonId();
        HashSet<long> named = [callerId, .. await reviewers.ReadNearIdsAsync(callerId, cancellationToken)];
        named.UnionWith(place.ProjectTemplateId is { } projectTemplateId
            ? await db.ProjectTemplateRequiredReviewers.Where(rule => rule.ProjectTemplateId == projectTemplateId).Select(rule => rule.PersonId).ToListAsync(cancellationToken)
            : await db.ProjectRequiredReviewers.Where(rule => rule.ProjectId == place.ProjectId).Select(rule => rule.PersonId).ToListAsync(cancellationToken));
        return (await reviewers.ReadEligibleAsync(place.TeamId, cancellationToken)).Where(person => named.Contains(person.Id)).ToList();
    }
}
