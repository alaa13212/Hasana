using Hasana.Application.Drafts;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.Drafts;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Drafts;

internal sealed class DraftService(HasanaDbContext db, IWorkChanges changes, ITaskAccess tasks, IDraftClearing clearing, IVisibility visibility, ICurrentSession session, IRichText richText, TimeProvider clock) : IDraftService
{
    private const int EXCERPT_LENGTH = 160;

    public async Task<FoundDraft> GetDraftAsync(DraftQuery query, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(query);
        if (session.IsAgent || await FindVisibleTaskAsync(query.TaskId, query.Kind, cancellationToken) is not { } task)
            return new FoundDraft(null);

        long me = session.RequirePersonId();
        Draft? draft = await db.Drafts.AsNoTracking().Include(item => item.Attachments)
            .Of(me, query).SingleOrDefaultAsync(cancellationToken);
        if (draft is null || ContentOf(draft).IsNothingOn(task))
            return new FoundDraft(null);

        return new FoundDraft(DraftView.From(draft, task) with { Text = await richText.NameForEditingAsync(draft.Text, cancellationToken) });
    }

    public async Task<long> SaveDraftAsync(SaveDraftForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        if (form.Text.Length <= MaxTypedLengthOf(form.Kind))
            form.Text = form.Text.WithoutMentionNames();

        if (form.Text.Length > MaxLengthOf(form.Kind))
            throw new RefusedException(form.Kind == DraftKind.Description ? Refusal.DescriptionTooLong : Refusal.CommentTooLong);

        if (session.IsAgent)
            throw new RefusedException(Refusal.UnknownTask);

        long version = 0;
        await changes.ChangeTasksAsync([form.TaskId], async () => version = await KeepAsync(form, cancellationToken), cancellationToken);
        return version;
    }

    public async Task DiscardDraftAsync(DraftQuery query, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(query);
        if (session.IsAgent)
            return;

        await changes.ChangeTasksAsync([query.TaskId], async () =>
        {
            long me = session.RequirePersonId();
            await db.HoldPersonAsync(me, cancellationToken);
            Draft? draft = await db.Drafts.Of(me, query).SingleOrDefaultAsync(cancellationToken);
            if (draft is not null)
                await clearing.RemoveAsync(draft, cancellationToken);
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<DraftSummary>> GetMyDraftsAsync(CancellationToken cancellationToken)
    {
        if (session.IsAgent)
            return [];

        long me = session.RequirePersonId();
        List<Draft> drafts = await db.Drafts.AsNoTracking().Include(item => item.Attachments).Where(item => item.AuthorId == me).OrderByDescending(item => item.UpdatedAt).ToListAsync(cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        long[] taskIds = drafts.Select(item => item.TaskId).Distinct().ToArray();
        Dictionary<long, TaskItem> readable = await db.Tasks.AsNoTracking().Include(task => task.Project).Where(scope.Tasks).Where(task => taskIds.Contains(task.Id)).ToDictionaryAsync(task => task.Id, cancellationToken);
        List<Draft> listed = new();
        foreach (Draft draft in drafts)
        {
            if (!readable.TryGetValue(draft.TaskId, out TaskItem? task) || ContentOf(draft).IsNothingOn(task) || (draft.Kind == DraftKind.Description && !await tasks.CanChangeAsync(task, cancellationToken)))
                continue;

            listed.Add(draft);
        }

        IReadOnlyList<string> excerpts = await richText.ExcerptAsync(listed.Select(draft => draft.Text).ToList(), EXCERPT_LENGTH, cancellationToken);
        return listed.Zip(excerpts, (draft, excerpt) => DraftSummary.From(new ListedDraft(draft, readable[draft.TaskId], excerpt))).ToList();
    }

    private static int MaxTypedLengthOf(DraftKind kind) => kind == DraftKind.Description ? TaskItem.MAX_TYPED_DESCRIPTION_LENGTH : Comment.MAX_TYPED_BODY_LENGTH;

    private static int MaxLengthOf(DraftKind kind) => kind == DraftKind.Description ? TaskItem.MAX_DESCRIPTION_LENGTH : Comment.MAX_BODY_LENGTH;

    private static Content ContentOf(Draft draft) => new(draft.Kind, draft.Text, draft.Attachments.Count + draft.Links.Count);

    private static bool IsChanged(Draft draft, Save save) =>
        draft.Version == 0
        || draft.Text != save.Form.Text
        || !draft.Attachments.Select(file => file.Id).Order().SequenceEqual(save.Files.Select(file => file.Id).Order())
        || !draft.Links.Select(link => (link.Url, link.Name)).SequenceEqual(save.Links.Select(link => (link.Url, link.Name)));

    /// <summary>Keeps or removes the caller's draft, with the task rows held; answers the version it stands at, or 0.</summary>
    private async Task<long> KeepAsync(SaveDraftForm form, CancellationToken cancellationToken)
    {
        long me = session.RequirePersonId();
        await db.HoldPersonAsync(me, cancellationToken);
        TaskItem task = await RequireTaskAsync(form.TaskId, form.Kind, cancellationToken);
        Draft? draft = await db.Drafts.Include(item => item.Attachments).Of(me, new DraftQuery { TaskId = form.TaskId, Kind = form.Kind }).SingleOrDefaultAsync(cancellationToken);
        bool isComment = form.Kind == DraftKind.Comment;
        Save save = new(form, isComment ? await FindFilesAsync(form, draft?.Id, cancellationToken) : [],
            isComment ? form.Links.Select(link => new DraftLink { Url = link.Url, Name = link.Name.Trim() }).ToList() : []);
        if (new Content(form.Kind, form.Text, save.Files.Count + save.Links.Count).IsNothingOn(task))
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
            Kind = form.Kind,
            BasedOn = isComment ? string.Empty : task.Description,
            IsTaskClosedAtStart = task.IsClosed,
        }).Entity;
        bool isChanged = IsChanged(draft, save);
        foreach (Attachment dropped in draft.Attachments.Where(file => save.Files.All(other => other.Id != file.Id)).ToList())
            await clearing.ReleaseAsync(dropped, cancellationToken);

        foreach (Attachment file in save.Files)
            file.Draft = draft;

        if (isChanged)
        {
            draft.Text = form.Text;
            draft.Links = save.Links;
            draft.Version++;
            draft.UpdatedAt = clock.GetUtcNow();
        }

        return draft.Version;
    }

    /// <summary>The task the caller may keep a draft of <paramref name="kind" /> on: one they may read, and for a description change.</summary>
    private Task<TaskItem> RequireTaskAsync(long taskId, DraftKind kind, CancellationToken cancellationToken) =>
        kind == DraftKind.Description ? tasks.FindForChangeAsync(taskId, cancellationToken) : tasks.RequireReadAsync(taskId, cancellationToken);

    /// <summary>The task the caller may keep a draft of <paramref name="kind" /> on; null when they may not read it, or for a description may not change it.</summary>
    private async Task<TaskItem?> FindVisibleTaskAsync(long taskId, DraftKind kind, CancellationToken cancellationToken)
    {
        try
        {
            return await RequireTaskAsync(taskId, kind, cancellationToken);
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

    /// <summary>What a draft holds, as far as whether it is worth keeping goes.</summary>
    private readonly record struct Content(DraftKind Kind, string Text, int FileAndLinkCount)
    {
        /// <summary>Whether it is empty, or a description that is the one <paramref name="task" /> has.</summary>
        public bool IsNothingOn(TaskItem task) =>
            Kind == DraftKind.Description ? Text.Length == 0 || Text == task.Description : string.IsNullOrWhiteSpace(Text) && FileAndLinkCount == 0;
    }

    /// <summary>A save of a draft: what the caller sent, the task, and the files and links that stand.</summary>
    private readonly record struct Save(SaveDraftForm Form, List<Attachment> Files, List<DraftLink> Links);
}
