using Hasana.Domain.Import;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

internal sealed class ImportShares(HasanaDbContext db, IImportPeople people, IAsanaTeams teams) : IImportShares
{
    public async Task<IReadOnlyList<HeldShare>> HoldAsync(IReadOnlyList<AsanaShare> shares, CancellationToken cancellationToken)
    {
        List<HeldShare> held = new();
        foreach (AsanaShare share in shares)
            held.Add(new HeldShare(share, share.IsTeam ? null : await people.FindAsync(share.Member, cancellationToken)));

        await db.HoldPeopleAsync(held.Select(found => found.PersonId).OfType<long>().ToArray(), cancellationToken);
        return held;
    }

    public async Task<IReadOnlyList<long>> SettleAsync(IReadOnlyList<HeldShare> shares, ShareTarget target, CancellationToken cancellationToken)
    {
        bool isPrivate = target.Visibility == ItemVisibility.Private;
        HashSet<long> memberIds = new();
        foreach ((AsanaShare share, long? personId) in shares)
        {
            if (share.IsTeam)
            {
                if ((isPrivate || share.CanEdit) && !await BecameTeamOfAsync(share.Member, target, cancellationToken))
                    target.Report.Add(new ReportedLoss(isPrivate ? target.TeamDropped : target.EditingLost, share.Member.Name));

                continue;
            }

            if (personId is { } id)
            {
                if (await target.CanChangeAsync(id))
                    continue;

                if (isPrivate)
                    memberIds.Add(id);
            }

            if (share.CanEdit)
                target.Report.Add(new ReportedLoss(target.EditingLost, share.Member.Name));
        }

        return memberIds.ToList();
    }

    /// <summary>Whether the team <paramref name="target" /> goes to is the one <paramref name="asanaTeam" /> became.</summary>
    private async Task<bool> BecameTeamOfAsync(AsanaPerson asanaTeam, ShareTarget target, CancellationToken cancellationToken)
    {
        if (target.TeamId is not { } teamId)
            return false;

        if (asanaTeam.Gid == target.AsanaTeamGid)
            return true;

        return asanaTeam.Name?.CutTo(AsanaImport.MAX_NAME_LENGTH) is { } name && (await teams.ReadAsync([name], cancellationToken)).TryGetValue(name, out long became) && became == teamId;
    }
}
