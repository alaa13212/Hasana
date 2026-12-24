using System.Text;
using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Application.WizardRounds;
using Hasana.Domain.Attachments;
using Hasana.Domain.People;
using Hasana.Domain.Visibility;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.WizardRounds;

internal sealed class WizardRoundService(HasanaDbContext db, IWorkChanges changes, ITaskAccess tasks, IVisibility visibility, IWizardFiles files, IAttachmentStorage storage, IJobQueue jobs, ICurrentSession session, TimeProvider clock, ILogger<WizardRoundService> logger) : IWizardRoundService
{
    private const string EXTENSION_PATTERN = "%.json";

    /// <summary>How long the content of an answers file waits to be put on its task.</summary>
    private static readonly TimeSpan UNUSED_LIFETIME = TimeSpan.FromDays(1);

    public async Task<IReadOnlyList<WizardRoundSummary>> GetRoundsAsync(long taskId, CancellationToken cancellationToken)
    {
        await tasks.RequireReadAsync(taskId, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<Attachment> candidates = await db.ReadableAttachments(scope).AsNoTracking().OnTasksThemselves()
            .Where(file => file.TaskId == taskId && file.StorageKey != null && file.Scan == ScanState.Ready && file.Size <= WizardRound.MAX_BYTES && file.Answers == null
                           && EF.Functions.ILike(file.Name, EXTENSION_PATTERN))
            .OrderBy(file => file.AddedAt).ThenBy(file => file.Id)
            .ToListAsync(cancellationToken);
        WizardRound?[] rounds = await Task.WhenAll(candidates.Select(file => FindRoundAsync(file, cancellationToken)));
        long[] roundIds = candidates.Where((_, index) => rounds[index] is not null).Select(file => file.Id).ToArray();
        if (roundIds.Length == 0)
            return [];

        long me = session.RequirePersonId();
        List<WizardAnswersFile> finished = await FinishedFiles(roundIds).ToListAsync(cancellationToken);
        ILookup<long, WizardProgress> people = (await db.WizardAnswerSets.AsNoTracking().Include(set => set.Person)
                .Where(set => roundIds.Contains(set.RoundId) && (set.Answers.Any() || set.FinishedRevision != null))
                .OrderBy(set => set.Id).ToListAsync(cancellationToken))
            .ToLookup(set => set.RoundId, ProgressOf);
        return candidates.Zip(rounds).Where(pair => pair.Second is not null)
            .Select(pair => WizardRoundSummary.Of(pair.First, pair.Second!).BegunBy(people[pair.First.Id])).ToList();

        WizardProgress ProgressOf(WizardAnswerSet set)
        {
            WizardAnswersFile? file = finished.SingleOrDefault(item => item.RoundId == set.RoundId && item.Attachment.AddedById == set.PersonId);
            return set.PersonId == me ? WizardProgress.OfMine(set, file) : WizardProgress.Of(set, file);
        }
    }

    public async Task<WizardFileView> GetFileAsync(long attachmentId, CancellationToken cancellationToken)
    {
        Attachment attachment = await FindFileAsync(attachmentId, cancellationToken);
        WizardFileView view = WizardFileView.Of(attachment, (await files.ReadAsync(attachment, cancellationToken)).File);
        if (view.Round is null || await FindMineAsync(attachmentId, cancellationToken) is not { } mine)
            return view;

        long me = session.RequirePersonId();
        WizardAnswersFile? finished = await FinishedFiles([attachmentId]).SingleOrDefaultAsync(file => file.Attachment.AddedById == me, cancellationToken);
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

        await changes.ChangeTaskAsReaderAsync(attachment.TaskId!.Value, async _ =>
        {
            await FindFileAsync(attachment.Id, cancellationToken);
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
        }, cancellationToken);

        return kept!.Id;
    }

    /// <summary>The round <paramref name="file" /> is, or null; a file the storage does not give is logged and is none.</summary>
    private async Task<WizardRound?> FindRoundAsync(Attachment file, CancellationToken cancellationToken)
    {
        try
        {
            return (await files.ReadAsync(file, cancellationToken)).File.Round;
        }
        catch (Exception failure) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(failure, "Wizard rounds: attachment {AttachmentId} could not be read, so its task shows no round for it. Check that file storage answers.", file.Id);
            return null;
        }
    }

    /// <summary>The files, not taken off, of those who finished a round among <paramref name="roundIds" />.</summary>
    private IQueryable<WizardAnswersFile> FinishedFiles(long[] roundIds) => db.WizardAnswersFiles.AsNoTracking().Include(file => file.Attachment)
        .Where(file => file.RoundId != null && roundIds.Contains(file.RoundId.Value) && file.Attachment.DeletedAt == null);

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
        WizardAnswerSet set = new() { TaskId = round.TaskId!.Value, RoundId = round.Id, PersonId = session.RequirePersonId() };
        db.WizardAnswerSets.Add(set);
        return set;
    }
}
