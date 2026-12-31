using System.Text;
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
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.WizardRounds;

internal sealed class WizardRoundService(HasanaDbContext db, IWorkChanges changes, ITaskAccess tasks, IVisibility visibility, IWizardFiles files, IWizardAsks wizardAsks, IWizardProgressReader progress, IActivityLog activity, INoticeProducer notices, IUploadIntake intake, IExpectedMoves moves, ICurrentSession session, TimeProvider clock) : IWizardRoundService, IWizardAnswering
{
    private const string EXTENSION_PATTERN = "%.json";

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
        return view.AnsweredSoFar(mine.ToReplies(), WizardProgress.OfMine(mine, finished).Begun(mine.Answers.Count > 0));
    }

    public Task AnswerAsync(WizardAnswerForm form, CancellationToken cancellationToken) => AnswerAllAsync(form.AttachmentId, [form], cancellationToken);

    public async Task AnswerAllAsync(long attachmentId, IReadOnlyList<WizardAnswerForm> forms, CancellationToken cancellationToken)
    {
        foreach (WizardAnswerForm form in forms)
            RefusalRules.Enforce(form);

        (Attachment attachment, StoredWizardFile stored) = await RequireRoundAsync(attachmentId, cancellationToken);
        WizardRound round = stored.File.Round!;
        List<WizardReply> replies = forms.Select(form => form.ToReply() with { IsByAgent = session.IsAgent }).ToList();
        if (replies.Find(reply => !round.Takes(reply) || reply.Typed?.Contains('\0') == true || reply.Note.Contains('\0')) is { } wrong)
            throw new WizardAnswerRefusedException(Refusal.InvalidWizardAnswer, wrong);

        await changes.ChangeTaskAsReaderAsync(attachment.TaskId!.Value, async task =>
        {
            await FindFileAsync(attachment.Id, cancellationToken);
            await RequireOpenAsync(task, attachment.Id, cancellationToken);
            WizardAnswerSet set = await FindMyTrackedSetAsync(attachment.Id, cancellationToken) ?? AddSet(attachment);
            foreach (WizardReply reply in replies)
            {
                if (reply.IsByAgent && !set.TakesFromAgent(reply))
                    throw new WizardAnswerRefusedException(Refusal.WizardAnswerNotOpen, reply);

                if (reply.IsByAgent && set.WouldCloseOwnAnswer(reply, round))
                    throw new WizardAnswerRefusedException(Refusal.WizardFollowUpAnswered, reply);

                set.Take(reply, round);
            }
        }, cancellationToken);
    }

    public async Task<long> FinishAsync(long attachmentId, CancellationToken cancellationToken)
    {
        long me = session.RequirePersonId();
        (Attachment attachment, StoredWizardFile answered) = await RequireRoundAsync(attachmentId, cancellationToken);
        WizardAnswerSet read = await FindMineAsync(attachmentId, cancellationToken) ?? new WizardAnswerSet();
        IQueryable<Attachment> mine = db.Attachments.Where(file => file.Answers!.RoundId == attachmentId && file.AddedById == me);
        if (read.FinishedRevision == read.Revision && await mine.Select(file => (long?)file.Id).SingleOrDefaultAsync(cancellationToken) is { } standing)
            return standing;

        WizardReplies replies = read.ToReplies();
        Person person = await db.People.AsNoTracking().SingleAsync(someone => someone.Id == me, cancellationToken);
        DateTimeOffset now = clock.GetUtcNow();
        byte[] content = Encoding.UTF8.GetBytes(WizardAnswersWriter.Write(new WizardFinish(answered.File.Round!, replies, answered.Text) { PersonId = me, PersonName = person.Name, IsByAgent = session.IsAgent, At = now }));
        string name = WizardAnswersFile.NameFor(attachment.Name, me);
        using MemoryStream stream = new(content);
        UploadBatch upload = new([new FileIntake(name, stream, content.Length, content.Length)], PersonId: null);
        return await intake.StoreAsync(upload, async stored =>
        {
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

                if (kept is not null)
                {
                    kept.Delete(me, now);
                    await moves.TakeBackAsync(kept, cancellationToken);
                }

                WizardAnswersFile record = WizardAnswersFile.Of(replies, replies.CountIn(answered.File.Round!));
                record.RoundId = attachmentId;
                record.IsByAgent = session.IsAgent;
                if (set.Id == 0)
                    set.BringBack(record);
                else
                    set.FinishedRevision = isSameSet ? read.Revision : 0;

                kept = new Attachment
                {
                    TaskId = task.Id,
                    Name = name,
                    StorageKey = stored[0].Attachment.StorageKey,
                    Size = content.Length,
                    Scan = ScanState.Ready,
                    AddedById = me,
                    AddedAt = now,
                    Answers = record,
                };
                db.Attachments.Add(kept);
                await RecordFinishedAsync(task, await db.KeepWizardRoundAsync(attachment, answered.File.Round!, cancellationToken), cancellationToken);
            }, cancellationToken);

            return kept!.Id;
        }, cancellationToken);
    }

    public async Task ChangeAskedAsync(WizardAskForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long[] namedIds = form.PersonIds.Distinct().ToArray();
        await ChangeRoundAsync(form.AttachmentId, async (task, round) =>
        {
            await RequireOpenAsync(task, round.AttachmentId, cancellationToken);
            long[] removedIds = form.RemovedPersonIds.Except(namedIds).ToArray();
            foreach (WizardAsk ask in await db.WizardAsks.Where(ask => ask.RoundId == round.AttachmentId && removedIds.Contains(ask.PersonId)).ToListAsync(cancellationToken))
            {
                db.WizardAsks.Remove(ask);
                activity.Record(task, new ActivityChange(ActivityKind.WizardRoundAskWithdrawn, From: round.Title, TargetId: ask.PersonId));
            }

            await wizardAsks.NameAsync(new WizardNaming(task, round, namedIds), cancellationToken);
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

            await decide(task, await db.KeepWizardRoundAsync(attachment, stored.File.Round!, cancellationToken));
        }, cancellationToken);
    }

    /// <summary>
    ///     Records that the caller finished <paramref name="round" /> and tells whoever asked them, themselves too when it was their Agent, or who added the round when nobody
    ///     did; nobody when someone outside added it.
    /// </summary>
    private async Task RecordFinishedAsync(TaskItem task, TaskWizardRound round, CancellationToken cancellationToken)
    {
        long me = session.RequirePersonId();
        activity.Record(task, new ActivityChange(ActivityKind.WizardRoundFinished, To: round.Title));
        WizardAsk? ask = await db.WizardAsks.AsNoTracking().SingleOrDefaultAsync(ask => ask.RoundId == round.AttachmentId && ask.PersonId == me, cancellationToken);
        long? askerId = ask?.AskedById ?? await db.Attachments.Where(file => file.Id == round.AttachmentId).Select(file => file.AddedById).SingleAsync(cancellationToken);
        WizardRoundNotice notice = new(task.Id, round.AttachmentId, askerId is { } toldId ? [toldId] : []) { ShouldTellMaker = ask?.IsByAgent == true };
        await notices.ProduceWizardRoundFinishedAsync(notice, cancellationToken);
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

}
