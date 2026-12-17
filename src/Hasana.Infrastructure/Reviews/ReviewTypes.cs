using Hasana.Application.Refusals;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class ReviewTypes(HasanaDbContext db) : IReviewTypes
{
    public async Task<IReadOnlyList<TypeOffer>> ReadOfferedAsync(TaskItem task, CancellationToken cancellationToken)
    {
        List<HandOff> handOffs = await ReadHandOffsAsync(task.Id, cancellationToken);
        if (task.PersonIdBeforeAssignee(handOffs) is not { } beforeId)
            return [];

        List<long> sources = task.HandOffBeforeAssignee(handOffs) is { } link
            ? [link.TeamId]
            : await db.TeamMemberships.AsNoTracking()
                .Where(membership => membership.PersonId == beforeId)
                .OrderBy(membership => membership.Team.Name).ThenBy(membership => membership.TeamId)
                .Select(membership => membership.TeamId)
                .ToListAsync(cancellationToken);
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        Dictionary<long, long> sourceOf = new();
        foreach (long source in sources)
        {
            foreach (long teamId in tree.AncestorsOf(source).Prepend(source))
                sourceOf.TryAdd(teamId, source);
        }

        List<ReviewType> types = await db.ReviewTypes.AsNoTracking()
            .Include(type => type.Team)
            .Where(type => sourceOf.Keys.Contains(type.TeamId))
            .OrderBy(type => type.Team.Name).ThenBy(type => type.Name).ThenBy(type => type.Id)
            .ToListAsync(cancellationToken);
        return types.Select(type => new TypeOffer(type, sourceOf[type.TeamId], beforeId)).ToList();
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

        if (task.HandOffBeforeAssignee(await ReadHandOffsAsync(task.Id, cancellationToken)) is not { } link)
            return null;

        List<long> members = await db.TeamMemberships.AsNoTracking()
            .Where(membership => membership.TeamId == link.TeamId && membership.Role != TeamRole.Guest)
            .Select(membership => membership.PersonId)
            .ToListAsync(cancellationToken);
        return new ChainReturn(link.Id, link.PersonId, link.TeamId, members.Append(link.PersonId).ToHashSet());
    }

    private Task<List<HandOff>> ReadHandOffsAsync(long taskId, CancellationToken cancellationToken) =>
        db.HandOffs.AsNoTracking().Where(handOff => handOff.TaskId == taskId).ToListAsync(cancellationToken);
}
