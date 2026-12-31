using Hasana.Application.Reviews;
using Hasana.Domain.Extensions;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Reads the deliverable kinds a task offers and decides whether a deliverable may be asked as one.</summary>
internal interface IDeliverableKinds
{
    /// <summary>
    ///     The kinds turned on in the teams the task offers Review types of, and above them, by their team's name and their own; the pull
    ///     request kind only while the workspace has a GitHub App.
    /// </summary>
    Task<KindOffering> ReadOfferedAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>The kinds turned on in the team with <paramref name="teamId" /> and the teams above it, in the order and under the condition of <see cref="ReadOfferedAsync(TaskItem, CancellationToken)" />.</summary>
    Task<IReadOnlyList<DeliverableKind>> ReadOfferedAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>The kind <paramref name="kindId" /> when the task offers it, refused when it offers none such.</summary>
    Task<DeliverableKind> RequireOfferedAsync(TaskItem task, long kindId, CancellationToken cancellationToken);

    /// <summary>
    ///     The kind each form of <paramref name="forms" /> that names one asks its deliverable as, each offered by the task and carrying what
    ///     its form gives; refused when a form without a kind gives a link or pull request address.
    /// </summary>
    Task<IReadOnlyDictionary<DeliverableForm, DeliverableKind>> RequireAskedAsync(TaskItem task, IEnumerable<DeliverableForm> forms, CancellationToken cancellationToken);

    /// <summary>Refuses a <paramref name="link" /> that the kind of <paramref name="deliverable" /> does not take.</summary>
    void RequireLinkFits(Deliverable deliverable, string link);
}

/// <summary>The kinds a task offers, and all the kinds of the teams it offers them of, turned off or not, which stand in <paramref name="Tree" />.</summary>
internal readonly record struct KindOffering(IReadOnlyList<DeliverableKind> Offered, IReadOnlyList<DeliverableKind> All, TeamTree Tree)
{
    /// <summary>The id of the offered kind that <paramref name="offer" /> preselects, as it counts for the team the type is offered through, or for a team below it that takes its place; null for none.</summary>
    public long? IdPreselectedBy(TypeOffer offer)
    {
        long[] teamIds = Tree.SelfAndAbove(offer.SourceTeamId);
        long? standingId = All.Where(kind => teamIds.Contains(kind.TeamId)).ToList().WithoutShadowed(Tree).IdStandingFor(offer.Type.DeliverableKind);
        if (All.FirstOrDefault(kind => kind.Id == standingId) is not { IsOffered: true } standing)
            return null;

        TeamTree tree = Tree;
        return Offered.Where(kind => tree.IsSameOrBelow(kind.TeamId, offer.SourceTeamId) || kind.Id == standing.Id).ToList().IdStandingFor(standing);
    }
}
