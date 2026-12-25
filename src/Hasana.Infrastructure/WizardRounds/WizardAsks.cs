using Hasana.Application.Refusals;
using Hasana.Domain.Activity;
using Hasana.Domain.Attachments;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Visibility;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.WizardRounds;

internal sealed class WizardAsks(HasanaDbContext db, ITaskReaders readers, IChangeActor actor, IActivityLog activity, INoticeProducer notices, TimeProvider clock) : IWizardAsks
{
    public async Task RequireActiveAsync(long[] personIds, CancellationToken cancellationToken)
    {
        List<Person> people = await db.People.AsNoTracking().Where(person => personIds.Contains(person.Id)).ToListAsync(cancellationToken);
        if (people.Count < personIds.Length)
            throw new RefusedException(Refusal.UnknownPerson);

        if (people.Any(person => person.DeactivatedAt is not null))
            throw new RefusedException(Refusal.PersonDeactivated);
    }

    public async Task NameAsync(WizardNaming naming, CancellationToken cancellationToken)
    {
        (TaskItem task, TaskWizardRound round, long[] personIds) = naming;
        await db.HoldPeopleSharedAsync(personIds, cancellationToken);
        await RequireActiveAsync(personIds, cancellationToken);
        bool isReady = await db.Attachments.AnyAsync(file => file.Id == round.AttachmentId && file.Scan == ScanState.Ready, cancellationToken);
        List<WizardAsk> standing = await db.WizardAsks.Where(ask => ask.RoundId == round.AttachmentId && personIds.Contains(ask.PersonId)).ToListAsync(cancellationToken);
        IReadOnlySet<long> outsiders = await readers.FindOutsidersAsync(personIds, task.Id, cancellationToken);
        long[] askedIds = personIds.Where(personId => outsiders.Contains(personId) || standing.All(ask => ask.PersonId != personId)).ToArray();
        DateTimeOffset now = clock.GetUtcNow();
        foreach (long personId in askedIds)
        {
            WizardAsk? ask = standing.SingleOrDefault(ask => ask.PersonId == personId);
            if (ask is null)
                db.WizardAsks.Add(ask = new WizardAsk { RoundId = round.AttachmentId, PersonId = personId, TaskId = task.Id });

            ask.AskedById = actor.RequirePersonId();
            ask.IsByAgent = actor.IsAgent;
            ask.AskedAt = now;
            ask.IsTold = isReady;
            if (outsiders.Contains(personId))
                db.TaskFollowers.Add(new TaskFollower { TaskId = task.Id, PersonId = personId });

            activity.Record(task, new ActivityChange(ActivityKind.WizardRoundAsked, To: round.Title, TargetId: personId));
        }

        if (!isReady)
            return;

        List<long> finishedIds = await db.FinishedWizardFiles([round.AttachmentId]).Select(file => file.Attachment.AddedById!.Value).ToListAsync(cancellationToken);
        await notices.ProduceWizardRoundAskedAsync(new WizardRoundNotice(task.Id, round.AttachmentId, askedIds.Except(finishedIds).ToArray()) { ShouldTellMaker = actor.IsAgent }, cancellationToken);
    }

    public async Task TellNamedAsync(long[] roundIds, CancellationToken cancellationToken) =>
        await TellUntoldAsync(await RenewAsync(db.WaitingWizardAsks().Where(ask => roundIds.Contains(ask.RoundId)), cancellationToken), cancellationToken);

    public async Task RenewOnTaskAsync(long taskId, CancellationToken cancellationToken)
    {
        IQueryable<WizardAsk> unfinished = db.UnfinishedWizardAsks().Where(ask => ask.TaskId == taskId);
        await RenewAsync(unfinished, cancellationToken);
        await TellUntoldAsync(await unfinished.InStandingRounds().ToListAsync(cancellationToken), cancellationToken);
    }

    public async Task RenewAsync(long roundId, CancellationToken cancellationToken)
    {
        IQueryable<WizardAsk> unfinished = db.UnfinishedWizardAsks().Where(ask => ask.RoundId == roundId);
        await RenewAsync(unfinished, cancellationToken);
        await TellUntoldAsync(await unfinished.InOpenRounds().ToListAsync(cancellationToken), cancellationToken);
    }

    public async Task TellRestoredAsync(long[] taskIds, CancellationToken cancellationToken) =>
        await TellUntoldAsync(await db.WaitingWizardAsks().Where(ask => taskIds.Contains(ask.TaskId) && !ask.IsTold).ToListAsync(cancellationToken), cancellationToken);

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

    /// <summary>Tells those of <paramref name="asks" /> not told yet who may read their task that whoever named them asks them.</summary>
    private async Task TellUntoldAsync(List<WizardAsk> asks, CancellationToken cancellationToken)
    {
        foreach (IGrouping<long, WizardAsk> onTask in asks.Where(ask => !ask.IsTold).GroupBy(ask => ask.TaskId))
        {
            IReadOnlySet<long> outsiders = await readers.FindOutsidersAsync(onTask.Select(ask => ask.PersonId).Distinct().ToArray(), onTask.Key, cancellationToken);
            foreach (IGrouping<(long RoundId, Maker Maker), WizardAsk> told in onTask.Where(ask => !outsiders.Contains(ask.PersonId)).GroupBy(ask => (ask.RoundId, Maker.Of(ask.AskedById, ask.IsByAgent))))
            {
                (long roundId, Maker maker) = told.Key;
                foreach (WizardAsk ask in told)
                    ask.IsTold = true;

                WizardRoundNotice notice = new(onTask.Key, roundId, told.Select(ask => ask.PersonId).ToArray()) { Maker = maker, ShouldTellMaker = maker.Kind == ActorKind.Agent };
                await notices.ProduceWizardRoundAskedAsync(notice, cancellationToken);
            }
        }
    }

    private async Task TellAsync(List<WizardAsk> asks, CancellationToken cancellationToken)
    {
        foreach (WizardAsk ask in asks)
            ask.IsTold = true;

        if (asks is [{ TaskId: var taskId, RoundId: var roundId }, ..])
            await notices.ProduceWizardRoundAskedAsync(new WizardRoundNotice(taskId, roundId, asks.Select(ask => ask.PersonId).ToArray()), cancellationToken);
    }
}
