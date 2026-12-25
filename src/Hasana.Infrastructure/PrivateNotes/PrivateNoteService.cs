using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Application.PrivateNotes;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Domain.PrivateNotes;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.PrivateNotes;

internal sealed class PrivateNoteService(
    HasanaDbContext db,
    IWorkChanges changes,
    ITaskService tasks,
    INewTaskMentions mentions,
    INoticeProducer notices,
    IRichText richText,
    IMarkdownText markdownText,
    IJobQueue jobs,
    ICurrentSession session) : IPrivateNoteService
{
    public async Task<IReadOnlyList<PrivateNoteSummary>> GetNotesAsync(CancellationToken cancellationToken)
    {
        List<ListedPrivateNote> notes = await db.OwnPrivateNotes(session).OrderByDescending(note => note.Id).Select(ListedPrivateNote.FROM_NOTE).ToListAsync(cancellationToken);
        IReadOnlyList<string> excerpts = await richText.ExcerptAsync(notes.Select(note => note.UntitledText), PrivateNoteSummary.EXCERPT_LENGTH, cancellationToken);
        return notes.Zip(excerpts, PrivateNoteSummary.From).ToList();
    }

    public async Task<PrivateNoteDetail> GetNoteAsync(long noteId, CancellationToken cancellationToken)
    {
        PrivateNote note = await db.OwnPrivateNotes(session).AsNoTracking().Include(item => item.Attachments).ThenInclude(file => file.AddedBy).RequireAsync(noteId, cancellationToken);
        return PrivateNoteDetail.From(note, (await richText.ShowAsync(note.Description, canEdit: true, cancellationToken)).AsSaved(note.DescriptionVersion));
    }

    public async Task<long> AddNoteAsync(CancellationToken cancellationToken)
    {
        PrivateNote? added = null;
        await ChangeAsync(async notes =>
        {
            if (await notes.CountAsync(cancellationToken) >= PrivateNote.MAX_COUNT)
                throw new RefusedException(Refusal.TooManyPrivateNotes);

            added = db.PrivateNotes.Add(new PrivateNote { PersonId = session.RequirePersonId() }).Entity;
        }, cancellationToken);
        return added!.Id;
    }

    public async Task<int> RenameNoteAsync(PrivateNoteTitleForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        int version = 0;
        await ChangeAsync(async notes =>
        {
            PrivateNote note = await notes.RequireAsync(form.NoteId, cancellationToken);
            note.Rename(form.Title.Trim(), form.Turn);
            version = note.TitleVersion;
        }, cancellationToken);
        return version;
    }

    public async Task<SavedDescription> DescribeNoteAsync(PrivateNoteTextForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        StoredText text = TextLimit.OF_PRIVATE_NOTE.Store(form.Description, markdownText, cancellationToken);
        string standing = string.Empty;
        int version = 0;
        await ChangeAsync(async notes =>
        {
            PrivateNote note = await notes.RequireAsync(form.NoteId, cancellationToken);
            note.Describe(text, form.Turn);
            standing = note.Description;
            version = note.DescriptionVersion;
        }, cancellationToken);
        return (await richText.ShowAsync(standing, canEdit: true, cancellationToken)).AsSaved(version);
    }

    public Task AddToNoteAsync(PrivateNoteAdditionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        return ChangeAsync(async notes =>
        {
            PrivateNote note = await notes.RequireAsync(form.NoteId, cancellationToken);
            note.Describe(TextLimit.OF_PRIVATE_NOTE.Store(note.Description.AppendWord(form.Markdown), markdownText, cancellationToken), new SaveTurn());
        }, cancellationToken);
    }

    public Task DeleteNoteAsync(long noteId, CancellationToken cancellationToken) =>
        ChangeAsync(async notes =>
        {
            PrivateNote note = await notes.Include(item => item.Attachments).RequireAsync(noteId, cancellationToken);
            foreach (string key in note.Attachments.Select(file => file.StorageKey).OfType<string>())
                await jobs.EnqueueAsync(new ReleaseAttachmentContent(key), cancellationToken);

            db.Attachments.RemoveRange(note.Attachments);
            db.PrivateNotes.Remove(note);
        }, cancellationToken);

    public async Task<long> TurnIntoTaskAsync(PrivateNoteTaskForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await db.OwnPrivateNotes(session).AsNoTracking().RequireAsync(form.NoteId, cancellationToken);
        long taskId = 0;
        await changes.ChangeTogetherAsync(async () =>
        {
            taskId = await tasks.CreateTaskAsync(new NewTaskForm { Name = form.Name, ProjectId = form.ProjectId, IsOwnWhereAllowed = true }, cancellationToken);
            await changes.ChangeTasksAsync([taskId], () => MoveAsync(form.NoteId, taskId, cancellationToken), cancellationToken);
            await mentions.SettleAsync([taskId], cancellationToken);
        }, cancellationToken);
        return taskId;
    }

    /// <summary>Gives the task with <paramref name="taskId" />, whose row is held, the text and files of a note, which goes, and tells of those found infected.</summary>
    private async Task MoveAsync(long noteId, long taskId, CancellationToken cancellationToken)
    {
        await db.HoldPersonAsync(session.RequirePersonId(), cancellationToken);
        PrivateNote note = await db.OwnPrivateNotes(session).Include(item => item.Attachments).RequireAsync(noteId, cancellationToken);
        TaskItem task = await db.Tasks.SingleAsync(item => item.Id == taskId, cancellationToken);
        List<Attachment> files = note.Attachments.ToList();
        task.Describe(StoredText.Of(note.Description, markdownText, cancellationToken));
        foreach (Attachment file in files)
            (file.Task, file.PrivateNote, file.PrivateNoteId) = (task, null, null);

        await changes.SaveSoFarAsync(cancellationToken);
        db.PrivateNotes.Remove(note);
        await notices.ProduceFilesInfectedAsync(files, cancellationToken);
    }

    /// <summary>Changes the caller's notes, which are held while <paramref name="decide" /> runs on them.</summary>
    private Task ChangeAsync(Func<IQueryable<PrivateNote>, Task> decide, CancellationToken cancellationToken)
    {
        IQueryable<PrivateNote> notes = db.OwnPrivateNotes(session);
        return changes.ChangeOfPersonAsync(session.RequirePersonId(), () => decide(notes), cancellationToken);
    }
}
