using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.SignIn;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Extensions;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class DeliverableKinds(HasanaDbContext db, IReviewTypes types, ICurrentSession session, ISharedReads reads) : IDeliverableKinds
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
        return own.WithoutShadowed(await reads.ReadTeamTreeAsync(db, cancellationToken))
            .Where(kind => kind.IsOffered && (isGitHubConnected || !kind.IsMirrored))
            .ToList();
    }

    public async Task<DeliverableKind> RequireOfferedAsync(TaskItem task, long kindId, CancellationToken cancellationToken) =>
        (await ReadOfferedAsync(task, cancellationToken)).SingleOrDefault(kind => kind.Id == kindId) ?? throw new RefusedException(Refusal.UnknownDeliverableKind);

    public async Task<IReadOnlyDictionary<DeliverableForm, DeliverableKind>> RequireAskedAsync(TaskItem task, IEnumerable<DeliverableForm> forms, CancellationToken cancellationToken)
    {
        Dictionary<DeliverableForm, DeliverableKind> asked = new();
        foreach (DeliverableForm form in forms)
        {
            CarriedValue value = new(form.Link, form.PullRequestUrl);
            if (form.KindId is not { } kindId)
            {
                Require(DeliverableKind.CheckPlain(value));
                continue;
            }

            DeliverableKind kind = await RequireOfferedAsync(task, kindId, cancellationToken);
            if (kind.IsMirrored && form.TypeId is not null)
                throw new RefusedException(Refusal.DeliverableKindCarriesOther);

            Require(kind.Check(value));
            asked[form] = kind;
        }

        return asked;
    }

    public void RequireLinkFits(Deliverable deliverable, string link) => Require(deliverable.CheckLink(link));

    private static void Require(KindDenial? denial)
    {
        if (denial is { } refused)
            throw new RefusedException(RefusalOf(refused));
    }

    private static Refusal RefusalOf(KindDenial denial) => denial switch
    {
        KindDenial.MissingLink => Refusal.MissingDeliverableLink,
        KindDenial.NotAWebAddress => Refusal.InvalidDeliverableLink,
        KindDenial.OtherHost => Refusal.DeliverableLinkWrongHost,
        KindDenial.MissingPullRequest => Refusal.InvalidPullRequestAddress,
        KindDenial.LinkNotCarried or KindDenial.PullRequestNotCarried => Refusal.DeliverableKindCarriesOther,
        _ => throw new ArgumentOutOfRangeException(nameof(denial)),
    };
}
