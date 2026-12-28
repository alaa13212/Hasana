using Hasana.Application.Drafts;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.Drafts;
using Hasana.Domain.Search;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Drafts;

internal sealed class DraftService(HasanaDbContext db, IDraftPlaces places, IDraftClearing clearing, ICurrentSession session, IRichText richText, IMarkdownText markdown, TimeProvider clock) : IDraftService
{
    private const int EXCERPT_LENGTH = 160;

    public async Task<FoundDraft> GetDraftAsync(DraftPlace place, CancellationToken cancellationToken)
    {
        if (session.IsAgent || !(await places.ReadAsync([place], cancellationToken)).TryGetValue(place, out DraftItem item))
            return new FoundDraft(null);

        long me = session.RequirePersonId();
        Draft? draft = await db.Drafts.AsNoTracking().Include(kept => kept.Attachments)
            .Of(me, place).SingleOrDefaultAsync(cancellationToken);
        if (draft is null || IsEmpty(draft))
            return new FoundDraft(null);

        IReadOnlyList<ShownText> shown = await richText.ShowAllAsync([draft.Text, draft.NextSteps], canEdit: true, cancellationToken);
        return new FoundDraft(DraftView.From(draft, new DraftReadout(item.IsTaskClosed, shown[0].Markdown, shown[1].Markdown) { Html = shown[0].Html, NextStepsHtml = shown[1].Html }));
    }

    public async Task<long> SaveDraftAsync(SaveDraftForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        if (session.IsAgent)
            throw new RefusedException(Refusal.UnknownTask);

        if (form.Place.Kind == DraftKind.Form)
            throw new RefusedException(Refusal.UnknownForm);

        await places.RequireReadAsync(form.Place, cancellationToken);
        TextLimit limit = DraftKindFacts.Of(form.Place.Kind).Limit;
        Written written = new(limit.Store(form.Text, markdown, cancellationToken), limit.Store(form.Update?.NextSteps ?? string.Empty, markdown, cancellationToken));
        long version = 0;
        await places.ChangeAsync(form.Place, async () => version = await KeepAsync(form, written, cancellationToken), cancellationToken);
        return version;
    }

    public async Task DiscardDraftAsync(DraftPlace place, CancellationToken cancellationToken)
    {
        if (session.IsAgent)
            return;

        await places.ChangeAsync(place, async () =>
        {
            long me = session.RequirePersonId();
            await db.HoldPersonAsync(me, cancellationToken);
            Draft? draft = await db.Drafts.Of(me, place).SingleOrDefaultAsync(cancellationToken);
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
        IReadOnlyDictionary<DraftPlace, DraftItem> readable = await places.ReadAsync(drafts.Select(draft => draft.Place).ToList(), cancellationToken);
        List<Draft> listed = drafts.Where(draft => readable.ContainsKey(draft.Place) && (draft.FormId is not null || !IsEmpty(draft))).ToList();
        List<IReadOnlyList<SubmittedAnswer>> answers = listed.Select(draft => draft.ReadAnswers()).ToList();
        IReadOnlyList<string> excerpts = await richText.ExcerptAsync(listed.Zip(answers, TextOf), EXCERPT_LENGTH, cancellationToken);
        return listed.Select((draft, index) => DraftSummary.From(new ListedDraft(draft, readable[draft.Place], excerpts[index], CountFiles(draft, answers[index])))).ToList();
    }

    /// <summary>The text that tells <paramref name="draft" />, whose answers to a Form are <paramref name="answers" />, from others in a list.</summary>
    private static string TextOf(Draft draft, IReadOnlyList<SubmittedAnswer> answers) =>
        answers.Select(answer => answer.Text).FirstOrDefault(text => !string.IsNullOrWhiteSpace(text)) ?? (string.IsNullOrWhiteSpace(draft.Text) ? draft.NextSteps : draft.Text);

    /// <summary>How many files and links <paramref name="draft" />, whose answers to a Form are <paramref name="answers" />, holds.</summary>
    private static int CountFiles(Draft draft, IReadOnlyList<SubmittedAnswer> answers) => draft.FormId is null ? draft.Attachments.Count + draft.Links.Count : answers.Sum(answer => answer.Files?.Count ?? 0);

    private static bool IsEmpty(Draft draft) => string.IsNullOrWhiteSpace(draft.Text) && string.IsNullOrWhiteSpace(draft.NextSteps) && string.IsNullOrWhiteSpace(draft.Title) && draft.Value is null && draft.GoalStatus is null
                                                 && draft.Attachments.Count + draft.Links.Count == 0;

    /// <summary>The links that stand on the comment the form is a draft of; none for a draft of anything else.</summary>
    private static List<DraftLink> LinksOf(SaveDraftForm form) =>
        form.Place.Kind == DraftKind.Comment ? form.Links.Select(link => new DraftLink { Url = link.Url, Name = link.Name.Trim() }).ToList() : [];

    private static bool IsChanged(Draft draft, Save save) =>
        draft.Version == 0
        || (draft.Text, draft.NextSteps) != (save.Written.Text.Value, save.Written.NextSteps.Value)
        || (draft.Title, draft.Value, draft.GoalStatus) != (save.Update.Title, save.Update.Value, save.Update.GoalStatus)
        || !draft.Attachments.Select(file => file.Id).Order().SequenceEqual(save.Files.Select(file => file.Id).Order())
        || !draft.Links.Select(link => (link.Url, link.Name)).SequenceEqual(save.Links.Select(link => (link.Url, link.Name)));

    /// <summary>Keeps or removes the caller's draft, with the row of its item held; answers the version it stands at, or 0.</summary>
    private async Task<long> KeepAsync(SaveDraftForm form, Written written, CancellationToken cancellationToken)
    {
        long me = session.RequirePersonId();
        await db.HoldPersonAsync(me, cancellationToken);
        DraftItem item = await places.RequireReadAsync(form.Place, cancellationToken);
        Draft? draft = await db.Drafts.Include(kept => kept.Attachments).Of(me, form.Place).SingleOrDefaultAsync(cancellationToken);
        Save save = new(written, form.Update ?? new DraftUpdateForm(), await FindFilesAsync(form, draft?.Id, cancellationToken), LinksOf(form));
        ListLimit.OF_COMMENT_ATTACHMENTS.RequireRoom(draft is null ? 0 : draft.Attachments.Count + draft.Links.Count, save.AttachmentCount);
        if (save.IsBlank)
        {
            if (draft is not null)
                await clearing.RemoveAsync(draft, cancellationToken);

            return 0;
        }

        if (draft is null && form.BaseVersion > 0)
            throw new RefusedException(Refusal.DraftGone);

        if (draft is null)
        {
            draft = Draft.In(form.Place, me);
            draft.IsTaskClosedAtStart = item.IsTaskClosed;
            db.Drafts.Add(draft);
        }

        bool isChanged = IsChanged(draft, save);
        foreach (Attachment dropped in draft.Attachments.Where(file => save.Files.All(other => other.Id != file.Id)).ToList())
            await clearing.ReleaseAsync(dropped, cancellationToken);

        foreach (Attachment file in save.Files)
            file.Draft = draft;

        if (isChanged)
        {
            draft.Write(written.Text, written.NextSteps);
            draft.Title = save.Update.Title;
            draft.Value = save.Update.Value;
            draft.GoalStatus = save.Update.GoalStatus;
            draft.Links = save.Links;
            draft.Version++;
            draft.UpdatedAt = clock.GetUtcNow();
        }

        return draft.Version;
    }

    /// <summary>The files the caller uploaded for the comment that the form names and no other draft holds; an id that is none of these is left out, and a draft of anything else has none.</summary>
    private async Task<List<Attachment>> FindFilesAsync(SaveDraftForm form, long? draftId, CancellationToken cancellationToken)
    {
        if (form.Place.Kind != DraftKind.Comment)
            return [];

        long me = session.RequirePersonId();
        long[] ids = form.AttachmentIds.Distinct().ToArray();
        return await db.Attachments.Where(file => ids.Contains(file.Id) && file.IsDraft && file.TaskId == form.Place.ItemId && file.AddedById == me && (file.DraftId == null || file.DraftId == draftId))
            .ToListAsync(cancellationToken);
    }

    /// <summary>A save of a draft: its texts, the rest of a Status update, and the files and links that stand.</summary>
    private readonly record struct Save(Written Written, DraftUpdateForm Update, List<Attachment> Files, List<DraftLink> Links)
    {
        public int AttachmentCount => Files.Count + Links.Count;

        public bool IsBlank => Written.IsBlank && string.IsNullOrWhiteSpace(Update.Title) && Update.Value is null && Update.GoalStatus is null && AttachmentCount == 0;
    }

    /// <summary>The texts of a draft as stored.</summary>
    private readonly record struct Written(StoredText Text, StoredText NextSteps)
    {
        public bool IsBlank => string.IsNullOrWhiteSpace(Text.Value) && string.IsNullOrWhiteSpace(NextSteps.Value);
    }
}
