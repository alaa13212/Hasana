using Hasana.Application.Drafts;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.Drafts;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Drafts;

internal sealed class DraftService(HasanaDbContext db, IWorkChanges changes, ITaskAccess tasks, IDraftClearing clearing, IVisibility visibility, ICurrentSession session, IRichText richText, IMarkdownText markdown, TimeProvider clock) : IDraftService
{
    private const int EXCERPT_LENGTH = 160;

    public async Task<FoundDraft> GetDraftAsync(long taskId, CancellationToken cancellationToken)
    {
        if (session.IsAgent || await FindVisibleTaskAsync(taskId, cancellationToken) is not { } task)
            return new FoundDraft(null);

        long me = session.RequirePersonId();
        Draft? draft = await db.Drafts.AsNoTracking().Include(item => item.Attachments)
            .Of(me, taskId).SingleOrDefaultAsync(cancellationToken);
        if (draft is null || IsEmpty(draft))
            return new FoundDraft(null);

        return new FoundDraft(DraftView.From(draft, new DraftReadout(task, await richText.NameForEditingAsync(draft.Text, cancellationToken))));
    }

    public async Task<long> SaveDraftAsync(SaveDraftForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        if (session.IsAgent)
            throw new RefusedException(Refusal.UnknownTask);

        await tasks.RequireReadAsync(form.TaskId, cancellationToken);
        StoredText text = TextLimit.OF_COMMENT.Store(form.Text, markdown, cancellationToken);
        long version = 0;
        await changes.ChangeTasksAsync([form.TaskId], async () => version = await KeepAsync(form, text, cancellationToken), cancellationToken);
        return version;
    }

    public async Task DiscardDraftAsync(long taskId, CancellationToken cancellationToken)
    {
        if (session.IsAgent)
            return;

        await changes.ChangeTasksAsync([taskId], async () =>
        {
            long me = session.RequirePersonId();
            await db.HoldPersonAsync(me, cancellationToken);
            Draft? draft = await db.Drafts.Of(me, taskId).SingleOrDefaultAsync(cancellationToken);
            if (draft is not null)
                await clearing.RemoveAsync(draft, cancellationToken);
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<DraftSummary>> GetMyDraftsAsync(CancellationToken cancellationToken)
    {
        if (session.IsAgent)
            return [];

        long me = session.RequirePersonId();
        List<Draft> drafts = await db.Drafts.AsNoTracking().Include(item => item.Attachments).Include(item => item.Form!.Project).Where(item => item.AuthorId == me).OrderByDescending(item => item.UpdatedAt).ToListAsync(cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        long[] taskIds = drafts.Select(item => item.TaskId).OfType<long>().Distinct().ToArray();
        Dictionary<long, TaskItem> readable = await db.Tasks.AsNoTracking().Include(task => task.Project).Where(scope.Tasks).Where(task => taskIds.Contains(task.Id)).ToDictionaryAsync(task => task.Id, cancellationToken);
        List<Draft> listed = drafts.Where(draft => draft.TaskId is { } taskId ? readable.ContainsKey(taskId) && !IsEmpty(draft) : draft.Form is not null).ToList();
        List<IReadOnlyList<SubmittedAnswer>> answers = listed.Select(draft => draft.ReadAnswers()).ToList();
        IEnumerable<string> texts = listed.Zip(answers, (draft, given) => given.Select(answer => answer.Text).FirstOrDefault(text => !string.IsNullOrWhiteSpace(text)) ?? draft.Text);
        IReadOnlyList<string> excerpts = await richText.ExcerptAsync(texts, EXCERPT_LENGTH, cancellationToken);
        return listed.Select((draft, place) => DraftSummary.From(new ListedDraft(draft, draft.TaskId is { } taskId ? readable[taskId] : null, excerpts[place], CountFiles(draft, answers[place])))).ToList();
    }

    /// <summary>How many files and links <paramref name="draft" />, whose answers to a Form are <paramref name="answers" />, holds.</summary>
    private static int CountFiles(Draft draft, IReadOnlyList<SubmittedAnswer> answers) => draft.FormId is null ? draft.Attachments.Count + draft.Links.Count : answers.Sum(answer => answer.Files?.Count ?? 0);

    private static bool IsEmpty(Draft draft) => string.IsNullOrWhiteSpace(draft.Text) && draft.Attachments.Count + draft.Links.Count == 0;

    private static bool IsChanged(Draft draft, Save save) =>
        draft.Version == 0
        || draft.Text != save.Text.Value
        || !draft.Attachments.Select(file => file.Id).Order().SequenceEqual(save.Files.Select(file => file.Id).Order())
        || !draft.Links.Select(link => (link.Url, link.Name)).SequenceEqual(save.Links.Select(link => (link.Url, link.Name)));

    /// <summary>Keeps or removes the caller's draft, with the task rows held; answers the version it stands at, or 0.</summary>
    private async Task<long> KeepAsync(SaveDraftForm form, StoredText text, CancellationToken cancellationToken)
    {
        long me = session.RequirePersonId();
        await db.HoldPersonAsync(me, cancellationToken);
        TaskItem task = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
        Draft? draft = await db.Drafts.Include(item => item.Attachments).Of(me, form.TaskId).SingleOrDefaultAsync(cancellationToken);
        Save save = new(text, await FindFilesAsync(form, draft?.Id, cancellationToken), form.Links.Select(link => new DraftLink { Url = link.Url, Name = link.Name.Trim() }).ToList());
        if (save.IsBlank)
        {
            if (draft is not null)
                await clearing.RemoveAsync(draft, cancellationToken);

            return 0;
        }

        if (draft is null && form.BaseVersion > 0)
            throw new RefusedException(Refusal.DraftGone);

        draft ??= db.Drafts.Add(new Draft
        {
            AuthorId = me,
            TaskId = form.TaskId,
            IsTaskClosedAtStart = task.IsClosed,
        }).Entity;
        bool isChanged = IsChanged(draft, save);
        foreach (Attachment dropped in draft.Attachments.Where(file => save.Files.All(other => other.Id != file.Id)).ToList())
            await clearing.ReleaseAsync(dropped, cancellationToken);

        foreach (Attachment file in save.Files)
            file.Draft = draft;

        if (isChanged)
        {
            draft.Write(save.Text);
            draft.Links = save.Links;
            draft.Version++;
            draft.UpdatedAt = clock.GetUtcNow();
        }

        return draft.Version;
    }

    /// <summary>The task with <paramref name="taskId" />; null when the caller may not read it.</summary>
    private async Task<TaskItem?> FindVisibleTaskAsync(long taskId, CancellationToken cancellationToken)
    {
        try
        {
            return await tasks.RequireReadAsync(taskId, cancellationToken);
        }
        catch (RefusedException)
        {
            return null;
        }
    }

    /// <summary>The files the caller uploaded for the comment that the form names and no other draft holds; an id that is none of these is left out.</summary>
    private async Task<List<Attachment>> FindFilesAsync(SaveDraftForm form, long? draftId, CancellationToken cancellationToken)
    {
        long me = session.RequirePersonId();
        long[] ids = form.AttachmentIds.Distinct().ToArray();
        return await db.Attachments.Where(file => ids.Contains(file.Id) && file.IsDraft && file.TaskId == form.TaskId && file.AddedById == me && (file.DraftId == null || file.DraftId == draftId))
            .ToListAsync(cancellationToken);
    }

    /// <summary>A save of a draft: its text as stored, and the files and links that stand.</summary>
    private readonly record struct Save(StoredText Text, List<Attachment> Files, List<DraftLink> Links)
    {
        public bool IsBlank => string.IsNullOrWhiteSpace(Text.Value) && Files.Count + Links.Count == 0;
    }
}
