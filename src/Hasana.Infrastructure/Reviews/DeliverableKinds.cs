using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Domain.Extensions;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class DeliverableKinds(HasanaDbContext db, IReviewTypes types) : IDeliverableKinds
{
    public async Task<KindOffering> ReadOfferedAsync(TaskItem task, CancellationToken cancellationToken)
    {
        TypeOffering offering = await types.ReadOfferingAsync(task, cancellationToken);
        return await ReadOfferedAsync(offering.SourceOf.Keys.ToArray(), await db.ReadTeamTreeAsync(cancellationToken), cancellationToken);
    }

    public async Task<IReadOnlyList<DeliverableKind>> ReadOfferedAsync(long teamId, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        return (await ReadOfferedAsync(tree.SelfAndAbove(teamId), tree, cancellationToken)).Offered;
    }

    public async Task<DeliverableKind> RequireOfferedAsync(TaskItem task, long kindId, CancellationToken cancellationToken) =>
        (await ReadOfferedAsync(task, cancellationToken)).Offered.SingleOrDefault(kind => kind.Id == kindId) ?? throw new RefusedException(Refusal.UnknownDeliverableKind);

    public async Task<IReadOnlyDictionary<DeliverableForm, DeliverableKind>> RequireAskedAsync(TaskItem task, IEnumerable<DeliverableForm> forms, CancellationToken cancellationToken)
    {
        Dictionary<DeliverableForm, DeliverableKind> asked = new();
        foreach (DeliverableForm form in forms)
        {
            CarriedValue value = new(form.Link, form.PullRequestUrl);
            if (form.KindId is not { } kindId)
            {
                DeliverableKind.CheckPlain(value)?.ToRefusal().Throw();
                continue;
            }

            DeliverableKind kind = await RequireOfferedAsync(task, kindId, cancellationToken);
            kind.Check(value)?.ToRefusal().Throw();
            asked[form] = kind;
        }

        return asked;
    }

    public void RequireLinkFits(Deliverable deliverable, string link) => deliverable.CheckLink(link)?.ToRefusal().Throw();

    /// <summary>What the teams of <paramref name="tree" /> with <paramref name="teamIds" /> offer.</summary>
    private async Task<KindOffering> ReadOfferedAsync(long[] teamIds, TeamTree tree, CancellationToken cancellationToken)
    {
        bool isGitHubConnected = await db.GitHubConnections.AnyAsync(cancellationToken);
        List<DeliverableKind> own = await db.DeliverableKinds.Current().AsNoTracking()
            .Include(kind => kind.Team)
            .Where(kind => teamIds.Contains(kind.TeamId))
            .OrderBy(kind => kind.Team.Name).ThenBy(kind => kind.Name).ThenBy(kind => kind.Id)
            .ToListAsync(cancellationToken);
        List<DeliverableKind> offered = own.WithoutShadowed(tree).Where(kind => kind.IsOffered && (isGitHubConnected || !kind.IsMirrored)).ToList();
        return new KindOffering(offered, own, tree);
    }
}
