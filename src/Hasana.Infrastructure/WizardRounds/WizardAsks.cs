using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.WizardRounds;

internal sealed class WizardAsks(HasanaDbContext db, INoticeProducer notices, TimeProvider clock) : IWizardAsks
{
    public Task RenewOnTaskAsync(long taskId, CancellationToken cancellationToken) => RenewAsync(db.UnfinishedWizardAsks().Where(ask => ask.TaskId == taskId), cancellationToken);

    public Task RenewAsync(long roundId, CancellationToken cancellationToken) => RenewAsync(db.UnfinishedWizardAsks().Where(ask => ask.RoundId == roundId), cancellationToken);

    public async Task AskAgainAsync(long roundId, CancellationToken cancellationToken) =>
        await TellAsync(await RenewAsync(db.UnfinishedWizardAsks().Where(ask => ask.RoundId == roundId), cancellationToken), cancellationToken);

    public async Task AskAgainAsync(WizardAnswerer answerer, CancellationToken cancellationToken) =>
        await TellAsync(await RenewAsync(db.WizardAsks.InOpenRounds().Where(ask => ask.RoundId == answerer.RoundId && ask.PersonId == answerer.PersonId), cancellationToken), cancellationToken);

    private async Task<List<WizardAsk>> RenewAsync(IQueryable<WizardAsk> asks, CancellationToken cancellationToken)
    {
        List<WizardAsk> renewed = await asks.ToListAsync(cancellationToken);
        foreach (WizardAsk ask in renewed)
            ask.AskedAt = clock.GetUtcNow();

        return renewed;
    }

    private async Task TellAsync(List<WizardAsk> asks, CancellationToken cancellationToken)
    {
        if (asks is [{ TaskId: var taskId, RoundId: var roundId }, ..])
            await notices.ProduceWizardRoundAskedAsync(new WizardRoundNotice(taskId, roundId, asks.Select(ask => ask.PersonId).ToArray()), cancellationToken);
    }
}
