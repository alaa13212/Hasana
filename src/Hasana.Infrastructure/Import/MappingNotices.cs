using Hasana.Domain.Import;
using Hasana.Domain.Inbox;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class MappingNotices(HasanaDbContext db, IMappingSigners signers, INoticeProducer notices, TimeProvider clock) : IMappingNotices
{
    public async Task SyncAsync(long actorId, bool isActorTold, CancellationToken cancellationToken)
    {
        Dictionary<long, int> awaiting = await CountAwaitingBySignerAsync(cancellationToken);
        DateTimeOffset now = clock.GetUtcNow();
        foreach (InboxItem held in await db.InboxItems.Where(item => item.Kind == NoticeKind.MappingAwaitsSignOff).ToListAsync(cancellationToken))
        {
            if (!awaiting.Remove(held.RecipientId, out int rows))
            {
                db.InboxItems.Remove(held);
                continue;
            }

            if (rows > held.MappingRows)
                held.Renew(now);

            held.MappingRows = rows;
        }

        await notices.ProduceMappingAwaitsSignOffAsync(new MappingAwaiting(actorId, awaiting, isActorTold), cancellationToken);
        List<InboxItem> mended = await db.InboxItems.Where(item => item.Kind == NoticeKind.MappingSentBack && !db.ProjectMappings.Any(row => row.ProjectId == item.AsanaProjectId && row.SignOff == MappingSignOff.SentBack))
            .ToListAsync(cancellationToken);
        db.InboxItems.RemoveRange(mended);
    }

    public async Task TellSentBackAsync(MappingSentBack sentBack, CancellationToken cancellationToken)
    {
        db.InboxItems.RemoveRange(await db.InboxItems.Where(item => item.Kind == NoticeKind.MappingSentBack && item.AsanaProjectId == sentBack.ProjectId).ToListAsync(cancellationToken));
        await notices.ProduceMappingSentBackAsync(sentBack, cancellationToken);
    }

    /// <summary>How many rows await each person who signs some of them.</summary>
    private async Task<Dictionary<long, int>> CountAwaitingBySignerAsync(CancellationToken cancellationToken)
    {
        var teams = await db.ProjectMappings.Crawled().Where(row => row.SignOff == MappingSignOff.Awaiting && row.TeamId != null)
            .GroupBy(row => row.TeamId!.Value).Select(group => new { TeamId = group.Key, Rows = group.Count() }).ToListAsync(cancellationToken);
        Dictionary<long, MappingSigner> signersOf = await signers.ReadAsync(teams.Select(team => team.TeamId).ToList(), cancellationToken);
        return teams.SelectMany(team => signersOf[team.TeamId].PersonIds.Select(personId => (personId, team.Rows))).GroupBy(pair => pair.personId)
            .ToDictionary(group => group.Key, group => group.Sum(pair => pair.Rows));
    }
}
