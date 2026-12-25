using Hasana.Domain.Import;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

internal sealed class ImportShares(HasanaDbContext db, IImportPeople people, IAsanaTeams teams) : IImportShares
{
    public async Task<HeldShares> HoldAsync(AsanaShares shares, CancellationToken cancellationToken)
    {
        HeldShare? owner = shares.Owner is { } owning ? await FindAsync(owning, cancellationToken) : null;
        List<HeldShare> others = new();
        foreach (AsanaShare share in shares.Others)
            others.Add(await FindAsync(share, cancellationToken));

        HeldShares held = new(owner, others);
        await db.HoldPeopleAsync(held.All.Select(found => found.PersonId).OfType<long>().ToArray(), cancellationToken);
        return held;
    }

    public async Task<IReadOnlyList<long>> SettleAsync(HeldShares shares, ShareTarget target, CancellationToken cancellationToken)
    {
        bool isPrivate = target.Visibility == ItemVisibility.Private;
        IReadOnlyDictionary<string, long> teamsBecame = await teams.ReadAsync(shares.All.Where(held => held.Share.IsTeam).Select(held => TeamNameOf(held.Share)).OfType<string>().ToList(), cancellationToken);
        HashSet<long> memberIds = new();
        foreach ((AsanaShare share, long? personId) in shares.All)
        {
            if (share.IsTeam)
            {
                bool isTeamOfTarget = TeamNameOf(share) is { } name && teamsBecame.TryGetValue(name, out long became) && became == target.TeamId;
                if ((isPrivate || share.CanEdit) && !isTeamOfTarget)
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

    /// <summary>The name the crawled projects of the Asana team that <paramref name="share" /> names give it.</summary>
    private static string? TeamNameOf(AsanaShare share) => share.Member.Name?.CutTo(AsanaImport.MAX_NAME_LENGTH);

    private async Task<HeldShare> FindAsync(AsanaShare share, CancellationToken cancellationToken) => new(share, share.IsTeam ? null : await people.FindAsync(share.Member, cancellationToken));
}
