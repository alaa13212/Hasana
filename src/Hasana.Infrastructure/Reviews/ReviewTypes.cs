using Hasana.Application.Refusals;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class ReviewTypes(HasanaDbContext db) : IReviewTypes
{
    public async Task<TypeOffering?> ReadOfferingAsync(TaskItem task, CancellationToken cancellationToken)
    {
        List<HandOff> handOffs = await ReadHandOffsAsync(task.Id, cancellationToken);
        if (task.PersonIdBeforeAssignee(handOffs) is not { } beforeId)
            return null;

        List<long> sources = task.HandOffBeforeAssignee(handOffs) is { TeamId: { } linkTeamId } ? [linkTeamId] : await ReadTeamIdsOfAsync(beforeId, cancellationToken);
        return await OfferingOfAsync(sources, beforeId, cancellationToken);
    }

    public async Task<TypeOffering?> ReadKindOfferingAsync(TaskItem task, long callerId, CancellationToken cancellationToken)
    {
        if (await ReadOfferingAsync(task, cancellationToken) is { } offering)
            return offering;

        long personId = task.RequesterId ?? task.AssigneeId ?? callerId;
        return await OfferingOfAsync(await ReadTeamIdsOfAsync(personId, cancellationToken), personId, cancellationToken);
    }

    public async Task<IReadOnlyList<TypeOffer>> ReadOfferedAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (await ReadOfferingAsync(task, cancellationToken) is not { } offering)
            return [];

        (IReadOnlyDictionary<long, long> sourceOf, long beforeId) = offering;
        long[] teamIds = sourceOf.Keys.ToArray();
        List<ReviewType> types = await db.ReviewTypes.AsNoTracking()
            .Include(type => type.Team)
            .Where(type => teamIds.Contains(type.TeamId))
            .OrderBy(type => type.Team.Name).ThenBy(type => type.Name).ThenBy(type => type.Id)
            .ToListAsync(cancellationToken);
        return types.Select(type => new TypeOffer(type, sourceOf[type.TeamId], beforeId)).ToList();
    }

    public async Task<bool> HasWorkTypeLeftAsync(TaskItem task, IReadOnlyCollection<long> waitingIds, CancellationToken cancellationToken)
    {
        if (await ReadOfferingAsync(task, cancellationToken) is not { } offering)
            return false;

        long[] teamIds = offering.SourceOf.Keys.ToArray();
        return await db.ReviewTypes.AnyAsync(type => teamIds.Contains(type.TeamId) && type.Kind == ReviewKind.WorkReview && !waitingIds.Contains(type.Id), cancellationToken);
    }

    public async Task<TypeOffer> RequireOfferedAsync(TypeChoice choice, CancellationToken cancellationToken)
    {
        List<TypeOffer> offers = (await ReadOfferedAsync(choice.Task, cancellationToken))
            .Where(offered => offered.Type.Id == choice.TypeId && offered.Type.Kind == choice.Kind)
            .ToList();
        return offers.Count == 1 ? offers[0] : throw new RefusedException(Refusal.UnknownReviewType);
    }

    public async Task<ChainReturn?> ReadReturnAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (task.IsClosed || task.AssigneeId is null)
            return null;

        if (task.HandOffBeforeAssignee(await ReadHandOffsAsync(task.Id, cancellationToken)) is not { TeamId: { } teamId } link)
            return null;

        if (!await db.Teams.InUse().AnyAsync(team => team.Id == teamId, cancellationToken))
            return null;

        List<long> members = await db.TeamMemberships.AsNoTracking()
            .Where(membership => membership.TeamId == teamId && membership.Role != TeamRole.Guest)
            .Select(membership => membership.PersonId)
            .ToListAsync(cancellationToken);
        return new ChainReturn(link.Id, link.PersonId, teamId, members.Append(link.PersonId).ToHashSet());
    }

    private async Task<List<long>> ReadTeamIdsOfAsync(long personId, CancellationToken cancellationToken) =>
        await db.TeamMemberships.AsNoTracking()
            .Where(membership => membership.PersonId == personId)
            .OrderBy(membership => membership.Team.Name).ThenBy(membership => membership.TeamId)
            .Select(membership => membership.TeamId)
            .ToListAsync(cancellationToken);

    private async Task<TypeOffering> OfferingOfAsync(IReadOnlyList<long> sources, long beforeId, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        Dictionary<long, long> sourceOf = new();
        foreach (long source in sources)
        {
            foreach (long teamId in tree.SelfAndAbove(source))
                sourceOf.TryAdd(teamId, source);
        }

        return new TypeOffering(sourceOf, beforeId);
    }

    private Task<List<HandOff>> ReadHandOffsAsync(long taskId, CancellationToken cancellationToken) =>
        db.HandOffs.AsNoTracking().Where(handOff => handOff.TaskId == taskId).ToListAsync(cancellationToken);
}
