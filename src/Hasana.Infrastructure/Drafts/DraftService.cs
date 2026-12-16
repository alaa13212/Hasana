using System.Text.RegularExpressions;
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
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Drafts;

internal sealed class DraftService(HasanaDbContext db, IWorkChanges changes, ITaskAccess tasks, IDraftClearing clearing, IVisibility visibility, ICurrentSession session, TimeProvider clock) : IDraftService
{
    private const int EXCERPT_LENGTH = 160;

    private static readonly Regex MARKDOWN_LINK = new(@"!?\[([^\[\]]*)\]\([^()\s]*\)", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    public async Task<FoundDraft> GetDraftAsync(DraftQuery query, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(query);
        if (session.IsAgent || await FindVisibleTaskAsync(query.TaskId, query.Kind, cancellationToken) is not { } task)
            return new FoundDraft(null);

        long me = session.RequirePersonId();
        Draft? draft = await db.Drafts.AsNoTracking().Include(item => item.Attachments)
            .SingleOrDefaultAsync(item => item.AuthorId == me && item.TaskId == query.TaskId && item.Kind == query.Kind, cancellationToken);
        return new FoundDraft(draft is null || IsHidden(draft, task) ? null : ViewOf(draft, task));
    }

    public async Task<long> SaveDraftAsync(SaveDraftForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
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
            Draft? draft = await db.Drafts.SingleOrDefaultAsync(item => item.AuthorId == me && item.TaskId == query.TaskId && item.Kind == query.Kind, cancellationToken);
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
        List<DraftSummary> summaries = new();
        foreach (Draft draft in drafts)
        {
            if (!readable.TryGetValue(draft.TaskId, out TaskItem? task) || IsHidden(draft, task) || (draft.Kind == DraftKind.Description && !await tasks.CanChangeAsync(task, cancellationToken)))
                continue;

            summaries.Add(new DraftSummary(task.Id, task.Name, draft.Kind, ExcerptOf(draft.Text), draft.Attachments.Count + draft.Links.Count, draft.UpdatedAt));
        }

        return summaries;
    }

    private static int MaxLengthOf(DraftKind kind) => kind == DraftKind.Description ? TaskItem.MAX_DESCRIPTION_LENGTH : Comment.MAX_BODY_LENGTH;

    /// <summary>Whether the draft holds nothing worth keeping: empty, or a description that is the one the task has.</summary>
    private static bool IsNothingToKeep(Save save) =>
        save.Form.Kind == DraftKind.Description
            ? save.Form.Text.Length == 0 || save.Form.Text == save.Task.Description
            : string.IsNullOrWhiteSpace(save.Form.Text) && save.Files.Count + save.Links.Count == 0;

    /// <summary>Whether a stored draft holds nothing a screen shows, or a description that is now the one the task has.</summary>
    private static bool IsHidden(Draft draft, TaskItem task) =>
        draft.Kind == DraftKind.Description
            ? draft.Text.Length == 0 || draft.Text == task.Description
            : string.IsNullOrWhiteSpace(draft.Text) && draft.Attachments.Count == 0 && draft.Links.Count == 0;

    private static bool IsChanged(Draft draft, Save save) =>
        draft.Version == 0
        || draft.Text != save.Form.Text
        || !draft.Attachments.Select(file => file.Id).Order().SequenceEqual(save.Files.Select(file => file.Id).Order())
        || !draft.Links.Select(link => (link.Url, link.Name)).SequenceEqual(save.Links.Select(link => (link.Url, link.Name)));

    private static string ExcerptOf(string text)
    {
        string trimmed = MARKDOWN_LINK.Replace(text, "$1").Trim();
        return trimmed.Length <= EXCERPT_LENGTH ? trimmed : trimmed[..EXCERPT_LENGTH];
    }

    private static DraftView ViewOf(Draft draft, TaskItem task) => new(
        draft.Kind,
        draft.Text,
        draft.Version,
        draft.Kind == DraftKind.Description && draft.BasedOn != task.Description,
        draft.Kind == DraftKind.Description && task.IsClosed && !draft.IsTaskClosedAtStart,
        draft.Attachments.OrderBy(file => file.Id).Select(file => new DraftFileView(file.Id, file.Name, file.Size)).ToList(),
        draft.Links.Select(link => new DraftLinkView(link.Url, link.Name)).ToList());

    /// <summary>Keeps or removes the caller's draft, with the task rows held; answers the version it stands at, or 0.</summary>
    private async Task<long> KeepAsync(SaveDraftForm form, CancellationToken cancellationToken)
    {
        long me = session.RequirePersonId();
        await db.HoldPersonAsync(me, cancellationToken);
        TaskItem task = form.Kind == DraftKind.Description ? await tasks.FindForChangeAsync(form.TaskId, cancellationToken) : await tasks.RequireReadAsync(form.TaskId, cancellationToken);
        Draft? draft = await db.Drafts.Include(item => item.Attachments).SingleOrDefaultAsync(item => item.AuthorId == me && item.TaskId == form.TaskId && item.Kind == form.Kind, cancellationToken);
        bool isComment = form.Kind == DraftKind.Comment;
        Save save = new(form, task, isComment ? await FindFilesAsync(form, draft?.Id, cancellationToken) : [],
            isComment ? form.Links.Select(link => new DraftLink { Url = link.Url, Name = link.Name.Trim() }).ToList() : []);
        if (IsNothingToKeep(save))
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

    /// <summary>The task the caller may keep a draft of <paramref name="kind" /> on; null when they may not read it, or for a description may not change it.</summary>
    private async Task<TaskItem?> FindVisibleTaskAsync(long taskId, DraftKind kind, CancellationToken cancellationToken)
    {
        try
        {
            return kind == DraftKind.Description ? await tasks.FindForChangeAsync(taskId, cancellationToken) : await tasks.RequireReadAsync(taskId, cancellationToken);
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

    /// <summary>A save of a draft: what the caller sent, the task, and the files and links that stand.</summary>
    private readonly record struct Save(SaveDraftForm Form, TaskItem Task, List<Attachment> Files, List<DraftLink> Links);
}
