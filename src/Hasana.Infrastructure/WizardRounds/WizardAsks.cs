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
    public async Task NameAsync(WizardNaming naming, CancellationToken cancellationToken)
    {
        (TaskItem task, TaskWizardRound round, long[] personIds) = naming;
        await RequireActiveAsync(personIds, cancellationToken);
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
            if (outsiders.Contains(personId))
                db.TaskFollowers.Add(new TaskFollower { TaskId = task.Id, PersonId = personId });

            activity.Record(task, new ActivityChange(ActivityKind.WizardRoundAsked, To: round.Title, TargetId: personId));
        }

        if (!await db.Attachments.AnyAsync(file => file.Id == round.AttachmentId && file.Scan == ScanState.Ready, cancellationToken))
            return;

        List<long> finishedIds = await db.FinishedWizardFiles([round.AttachmentId]).Select(file => file.Attachment.AddedById!.Value).ToListAsync(cancellationToken);
        await notices.ProduceWizardRoundAskedAsync(new WizardRoundNotice(task.Id, round.AttachmentId, askedIds.Except(finishedIds).ToArray()) { ShouldTellMaker = actor.IsAgent }, cancellationToken);
    }

    public async Task TellNamedAsync(long roundId, CancellationToken cancellationToken)
    {
        List<WizardAsk> named = await RenewAsync(db.WaitingWizardAsks().Where(ask => ask.RoundId == roundId), cancellationToken);
        if (named.Count == 0)
            return;

        IReadOnlySet<long> outsiders = await readers.FindOutsidersAsync(named.Select(ask => ask.PersonId).ToArray(), named[0].TaskId, cancellationToken);
        foreach (IGrouping<Maker, WizardAsk> asks in named.Where(ask => !outsiders.Contains(ask.PersonId)).GroupBy(ask => new Maker(ask.IsByAgent ? ActorKind.Agent : ActorKind.Person, ask.AskedById)))
        {
            WizardRoundNotice notice = new(named[0].TaskId, roundId, asks.Select(ask => ask.PersonId).ToArray()) { Maker = asks.Key, ShouldTellMaker = asks.Key.Kind == ActorKind.Agent };
            await notices.ProduceWizardRoundAskedAsync(notice, cancellationToken);
        }
    }

    public Task RenewOnTaskAsync(long taskId, CancellationToken cancellationToken) => RenewAsync(db.UnfinishedWizardAsks().Where(ask => ask.TaskId == taskId), cancellationToken);

    public Task RenewAsync(long roundId, CancellationToken cancellationToken) => RenewAsync(db.UnfinishedWizardAsks().Where(ask => ask.RoundId == roundId), cancellationToken);

    public async Task AskAgainAsync(long roundId, CancellationToken cancellationToken) =>
        await TellAsync(await RenewAsync(db.UnfinishedWizardAsks().Where(ask => ask.RoundId == roundId), cancellationToken), cancellationToken);

    public async Task AskAgainAsync(WizardAnswerer answerer, CancellationToken cancellationToken) =>
        await TellAsync(await RenewAsync(db.WizardAsks.InOpenRounds().Where(ask => ask.RoundId == answerer.RoundId && ask.PersonId == answerer.PersonId), cancellationToken), cancellationToken);

    /// <summary>Refuses unless each of <paramref name="personIds" /> is the id of an active person, who stays active until the open change ends.</summary>
    private async Task RequireActiveAsync(long[] personIds, CancellationToken cancellationToken)
    {
        await db.HoldPeopleSharedAsync(personIds, cancellationToken);
        List<Person> people = await db.People.AsNoTracking().Where(person => personIds.Contains(person.Id)).ToListAsync(cancellationToken);
        if (people.Count < personIds.Length)
            throw new RefusedException(Refusal.UnknownPerson);

        if (people.Any(person => person.DeactivatedAt is not null))
            throw new RefusedException(Refusal.PersonDeactivated);
    }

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
