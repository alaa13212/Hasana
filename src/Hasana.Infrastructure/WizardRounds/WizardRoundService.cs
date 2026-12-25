using System.Text;
using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Application.WizardRounds;
using Hasana.Domain.Activity;
using Hasana.Domain.Attachments;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Tasks;
using Hasana.Infrastructure.Visibility;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.WizardRounds;

internal sealed class WizardRoundService(HasanaDbContext db, IWorkChanges changes, ITaskAccess tasks, IVisibility visibility, ITaskReaders readers, IWizardFiles files, IWizardAsks wizardAsks, IWizardProgressReader progress, IActivityLog activity, INoticeProducer notices, IAttachmentStorage storage, IJobQueue jobs, ICurrentSession session, TimeProvider clock) : IWizardRoundService
{
    private const string EXTENSION_PATTERN = "%.json";

    /// <summary>How long the content of an answers file waits to be put on its task.</summary>
    private static readonly TimeSpan UNUSED_LIFETIME = TimeSpan.FromDays(1);

    public async Task<IReadOnlyList<WizardRoundSummary>> GetRoundsAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<Attachment> candidates = await db.ReadableAttachments(scope).AsNoTracking().OnTasksThemselves()
            .Where(file => file.TaskId == taskId && file.StorageKey != null && file.Scan == ScanState.Ready && file.Size <= WizardRound.MAX_BYTES && file.Answers == null
                           && EF.Functions.ILike(file.Name, EXTENSION_PATTERN))
            .OrderBy(file => file.AddedAt).ThenBy(file => file.Id)
            .ToListAsync(cancellationToken);
        WizardRound?[] rounds = await Task.WhenAll(candidates.Select(async file => (await files.FindAsync(file, cancellationToken))?.File.Round));
        long[] roundIds = candidates.Where((_, index) => rounds[index] is not null).Select(file => file.Id).ToArray();
        if (roundIds.Length == 0)
            return [];

        bool canChange = await tasks.CanChangeAsync(task, cancellationToken);
        HashSet<long> closedIds = await db.TaskWizardRounds.Where(round => roundIds.Contains(round.AttachmentId) && round.ClosedAt != null).Select(round => round.AttachmentId).ToHashSetAsync(cancellationToken);
        ILookup<long, WizardProgress> people = await progress.ReadAsync(taskId, roundIds, cancellationToken);
        return candidates.Zip(rounds).Where(pair => pair.Second is not null).Select(pair => WizardRoundSummary.Of(pair.First, pair.Second!)
            .With(new WizardRoundReadout(task.IsClosed || closedIds.Contains(pair.First.Id), canChange && !task.IsClosed, people[pair.First.Id].ToList()))).ToList();
    }

    public async Task<WizardFileView> GetFileAsync(long attachmentId, CancellationToken cancellationToken)
    {
        Attachment attachment = await FindFileAsync(attachmentId, cancellationToken);
        WizardFileView view = WizardFileView.Of(attachment, (await files.ReadAsync(attachment, cancellationToken)).File);
        if (view.Round is null)
            return view;

        view = view.Closed(await db.Tasks.AnyAsync(task => task.Id == attachment.TaskId && task.ClosedAt != null, cancellationToken) || await IsClosedByHandAsync(attachmentId, cancellationToken));
        if (await FindMineAsync(attachmentId, cancellationToken) is not { } mine)
            return view;

        long me = session.RequirePersonId();
        WizardAnswersFile? finished = await db.FinishedWizardFiles([attachmentId]).SingleOrDefaultAsync(file => file.Attachment.AddedById == me, cancellationToken);
        return view.AnsweredSoFar(mine.ToReplies(), WizardProgress.OfMine(mine, finished));
    }

    public async Task AnswerAsync(WizardAnswerForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        (Attachment attachment, StoredWizardFile stored) = await RequireRoundAsync(form.AttachmentId, cancellationToken);
        WizardRound round = stored.File.Round!;
        WizardReply reply = form.ToReply();
        if (!round.Takes(reply) || reply.Typed?.Contains('\0') == true || reply.Note.Contains('\0'))
            throw new RefusedException(Refusal.InvalidWizardAnswer);

        await changes.ChangeTaskAsReaderAsync(attachment.TaskId!.Value, async task =>
        {
            await FindFileAsync(attachment.Id, cancellationToken);
            await RequireOpenAsync(task, attachment.Id, cancellationToken);
            WizardAnswerSet set = await FindMyTrackedSetAsync(attachment.Id, cancellationToken) ?? AddSet(attachment);
            set.Take(reply, round);
        }, cancellationToken);
    }

    public async Task<long> FinishAsync(long attachmentId, CancellationToken cancellationToken)
    {
        long me = session.RequirePersonId();
        (Attachment attachment, StoredWizardFile stored) = await RequireRoundAsync(attachmentId, cancellationToken);
        WizardAnswerSet read = await FindMineAsync(attachmentId, cancellationToken) ?? new WizardAnswerSet();
        IQueryable<Attachment> mine = db.Attachments.Where(file => file.Answers!.RoundId == attachmentId && file.AddedById == me);
        if (read.FinishedRevision == read.Revision && await mine.Select(file => (long?)file.Id).SingleOrDefaultAsync(cancellationToken) is { } standing)
            return standing;

        WizardReplies replies = read.ToReplies();
        Person person = await db.People.AsNoTracking().SingleAsync(someone => someone.Id == me, cancellationToken);
        DateTimeOffset now = clock.GetUtcNow();
        byte[] content = Encoding.UTF8.GetBytes(WizardAnswersWriter.Write(new WizardFinish(stored.File.Round!, replies, stored.Text) { PersonId = me, PersonName = person.Name, At = now }));
        string key = StorageKeyExtensions.NewStorageKey();
        await jobs.EnqueueAtAsync(new ReleaseAttachmentContent(key), now + UNUSED_LIFETIME, cancellationToken);
        using (MemoryStream stream = new(content))
            await storage.SaveAsync(key, stream, cancellationToken);

        Attachment? kept = null;
        await changes.ChangeTaskAsReaderAsync(attachment.TaskId!.Value, async task =>
        {
            await FindFileAsync(attachmentId, cancellationToken);
            await RequireOpenAsync(task, attachmentId, cancellationToken);
            WizardAnswerSet set = await FindMyTrackedSetAsync(attachmentId, cancellationToken) ?? AddSet(attachment);
            kept = await mine.SingleOrDefaultAsync(cancellationToken);
            bool isSameSet = set.Id == read.Id;
            if (kept is not null && isSameSet && set.FinishedRevision >= read.Revision)
                return;

            kept?.Delete(me, now);
            WizardAnswersFile record = WizardAnswersFile.Of(replies, replies.CountIn(stored.File.Round!));
            record.RoundId = attachmentId;
            if (set.Id == 0)
                set.BringBack(record);
            else
                set.FinishedRevision = isSameSet ? read.Revision : 0;

            kept = new Attachment
            {
                TaskId = task.Id,
                Name = WizardAnswersFile.NameFor(attachment.Name, me),
                StorageKey = key,
                Size = content.Length,
                Scan = ScanState.Ready,
                AddedById = me,
                AddedAt = now,
                Answers = record,
            };
            db.Attachments.Add(kept);
            await RecordFinishedAsync(task, await RequireKeptAsync(attachment, stored.File.Round!, cancellationToken), cancellationToken);
        }, cancellationToken);

        return kept!.Id;
    }

    public async Task ChangeAskedAsync(WizardAskForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long[] namedIds = form.PersonIds.Distinct().ToArray();
        await ChangeRoundAsync(form.AttachmentId, async (task, round) =>
        {
            await RequireOpenAsync(task, round.AttachmentId, cancellationToken);
            List<WizardAsk> standing = await db.WizardAsks.Where(ask => ask.RoundId == round.AttachmentId).ToListAsync(cancellationToken);
            foreach (WizardAsk ask in standing.Where(ask => form.RemovedPersonIds.Contains(ask.PersonId) && !namedIds.Contains(ask.PersonId)))
            {
                db.WizardAsks.Remove(ask);
                activity.Record(task, new ActivityChange(ActivityKind.WizardRoundAskWithdrawn, From: round.Title, TargetId: ask.PersonId));
            }

            await RequireActiveAsync(namedIds, cancellationToken);
            await AskAsync(new Naming(task, round, namedIds), standing, cancellationToken);
        }, cancellationToken);
    }

    public Task CloseAsync(long attachmentId, CancellationToken cancellationToken) => ChangeRoundAsync(attachmentId, (task, round) =>
    {
        if (round.ClosedAt is null)
        {
            round.ClosedAt = clock.GetUtcNow();
            activity.Record(task, new ActivityChange(ActivityKind.WizardRoundClosed, To: round.Title));
        }

        return Task.CompletedTask;
    }, cancellationToken);

    public Task ReopenAsync(long attachmentId, CancellationToken cancellationToken) => ChangeRoundAsync(attachmentId, async (task, round) =>
    {
        if (round.ClosedAt is null)
            return;

        round.ClosedAt = null;
        activity.Record(task, new ActivityChange(ActivityKind.WizardRoundReopened, To: round.Title));
        await wizardAsks.AskAgainAsync(attachmentId, cancellationToken);
    }, cancellationToken);

    /// <summary>Changes a round on an open task the caller may change.</summary>
    private async Task ChangeRoundAsync(long attachmentId, Func<TaskItem, TaskWizardRound, Task> decide, CancellationToken cancellationToken)
    {
        (Attachment attachment, StoredWizardFile stored) = await RequireRoundAsync(attachmentId, cancellationToken);
        await changes.ChangeTaskAsync(attachment.TaskId!.Value, async task =>
        {
            await FindFileAsync(attachmentId, cancellationToken);
            if (task.IsClosed)
                throw new RefusedException(Refusal.WizardRoundClosed);

            await decide(task, await RequireKeptAsync(attachment, stored.File.Round!, cancellationToken));
        }, cancellationToken);
    }

    /// <summary>Asks the people <paramref name="naming" /> names who are not among <paramref name="standing" />, or who are but may no longer read the task, and lets each read it.</summary>
    private async Task AskAsync(Naming naming, List<WizardAsk> standing, CancellationToken cancellationToken)
    {
        (TaskItem task, TaskWizardRound round, long[] personIds) = naming;
        IReadOnlySet<long> outsiders = await readers.FindOutsidersAsync(personIds, task.Id, cancellationToken);
        long[] askedIds = personIds.Where(personId => outsiders.Contains(personId) || standing.All(ask => ask.PersonId != personId)).ToArray();
        DateTimeOffset now = clock.GetUtcNow();
        foreach (long personId in askedIds)
        {
            WizardAsk? ask = standing.SingleOrDefault(ask => ask.PersonId == personId);
            if (ask is null)
                db.WizardAsks.Add(ask = new WizardAsk { RoundId = round.AttachmentId, PersonId = personId, TaskId = task.Id });

            ask.AskedById = session.RequirePersonId();
            ask.AskedAt = now;
            if (outsiders.Contains(personId))
                db.TaskFollowers.Add(new TaskFollower { TaskId = task.Id, PersonId = personId });

            activity.Record(task, new ActivityChange(ActivityKind.WizardRoundAsked, To: round.Title, TargetId: personId));
        }

        List<long> finishedIds = await db.FinishedWizardFiles([round.AttachmentId]).Select(file => file.Attachment.AddedById!.Value).ToListAsync(cancellationToken);
        await notices.ProduceWizardRoundAskedAsync(new WizardRoundNotice(task.Id, round.AttachmentId, askedIds.Except(finishedIds).ToArray()), cancellationToken);
    }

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

    /// <summary>Records that the caller finished <paramref name="round" /> and tells whoever asked them, or added the round when nobody did; nobody when someone outside added it.</summary>
    private async Task RecordFinishedAsync(TaskItem task, TaskWizardRound round, CancellationToken cancellationToken)
    {
        long me = session.RequirePersonId();
        activity.Record(task, new ActivityChange(ActivityKind.WizardRoundFinished, To: round.Title));
        long? askerId = await db.WizardAsks.Where(ask => ask.RoundId == round.AttachmentId && ask.PersonId == me).Select(ask => (long?)ask.AskedById).SingleOrDefaultAsync(cancellationToken)
                       ?? await db.Attachments.Where(file => file.Id == round.AttachmentId).Select(file => file.AddedById).SingleAsync(cancellationToken);
        await notices.ProduceWizardRoundFinishedAsync(new WizardRoundNotice(task.Id, round.AttachmentId, askerId is { } toldId ? [toldId] : []), cancellationToken);
    }

    /// <summary>What is kept of <paramref name="round" />, which <paramref name="attachment" /> holds, begun when nothing is yet.</summary>
    private async Task<TaskWizardRound> RequireKeptAsync(Attachment attachment, WizardRound round, CancellationToken cancellationToken)
    {
        if (await db.TaskWizardRounds.SingleOrDefaultAsync(item => item.AttachmentId == attachment.Id, cancellationToken) is { } standing)
            return standing;

        TaskWizardRound kept = new() { AttachmentId = attachment.Id, TaskId = attachment.TaskId!.Value, Title = round.Title.AsPlainName(TaskWizardRound.MAX_TITLE_LENGTH) };
        db.TaskWizardRounds.Add(kept);
        return kept;
    }

    private async Task RequireOpenAsync(TaskItem task, long roundId, CancellationToken cancellationToken)
    {
        if (task.IsClosed || await IsClosedByHandAsync(roundId, cancellationToken))
            throw new RefusedException(Refusal.WizardRoundClosed);
    }

    private Task<bool> IsClosedByHandAsync(long roundId, CancellationToken cancellationToken) =>
        db.TaskWizardRounds.AnyAsync(round => round.AttachmentId == roundId && round.ClosedAt != null, cancellationToken);

    /// <summary>The file the caller may open; refuses with <see cref="Refusal.UnknownAttachment" />.</summary>
    private async Task<Attachment> FindFileAsync(long attachmentId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<Attachment> readable = db.ReadableAttachments(scope).AsNoTracking().Include(file => file.AddedBy).Include(file => file.Answers);
        return await readable.SingleOrDefaultAsync(file => file.Id == attachmentId && file.StorageKey != null && file.Scan == ScanState.Ready, cancellationToken)
               ?? throw new RefusedException(Refusal.UnknownAttachment);
    }

    /// <summary>The attachment the caller may answer, with its round; refuses with <see cref="Refusal.UnknownAttachment" /> or <see cref="Refusal.NotWizardRound" />.</summary>
    private async Task<(Attachment Attachment, StoredWizardFile Stored)> RequireRoundAsync(long attachmentId, CancellationToken cancellationToken)
    {
        Attachment attachment = await FindFileAsync(attachmentId, cancellationToken);
        if (!attachment.IsOnTaskItself)
            throw new RefusedException(Refusal.NotWizardRound);

        StoredWizardFile stored = await files.ReadAsync(attachment, cancellationToken);
        return stored.File.Round is null ? throw new RefusedException(Refusal.NotWizardRound) : (attachment, stored);
    }

    private IQueryable<WizardAnswerSet> MySets(long roundId)
    {
        long me = session.RequirePersonId();
        return db.WizardAnswerSets.Include(set => set.Answers).Where(set => set.RoundId == roundId && set.PersonId == me);
    }

    private Task<WizardAnswerSet?> FindMineAsync(long roundId, CancellationToken cancellationToken) =>
        MySets(roundId).AsNoTracking().Include(set => set.Person).SingleOrDefaultAsync(cancellationToken);

    private Task<WizardAnswerSet?> FindMyTrackedSetAsync(long roundId, CancellationToken cancellationToken) => MySets(roundId).SingleOrDefaultAsync(cancellationToken);

    /// <summary>Begins the caller's answers to <paramref name="round" />.</summary>
    private WizardAnswerSet AddSet(Attachment round)
    {
        WizardAnswerSet set = WizardAnswerSet.Begin(round.TaskId!.Value, new WizardAnswerer(round.Id, session.RequirePersonId()));
        db.WizardAnswerSets.Add(set);
        return set;
    }

    /// <summary>A round of a task, with the ids of the people named to answer it.</summary>
    private readonly record struct Naming(TaskItem Task, TaskWizardRound Round, long[] PersonIds);
}
