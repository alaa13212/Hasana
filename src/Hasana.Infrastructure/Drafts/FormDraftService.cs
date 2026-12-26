using System.Text.Json;
using Hasana.Application.Drafts;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Attachments;
using Hasana.Domain.Drafts;
using Hasana.Domain.Forms;
using Hasana.Domain.Search;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Hasana.RemoteService;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Drafts;

internal sealed class FormDraftService(HasanaDbContext db, IWorkChanges changes, IDraftClearing clearing, ICurrentSession session, IRichText richText, IMarkdownText markdown, TimeProvider clock)
    : IFormDraftService
{
    public async Task<FoundFormDraft> GetFormDraftAsync(Guid key, CancellationToken cancellationToken)
    {
        if (session.IsAgent)
            return new FoundFormDraft(null);

        long me = session.RequirePersonId();
        Draft? draft = await db.Drafts.AsNoTracking().Include(item => item.Form!.Project).Include(item => item.Form!.Questions)
            .Where(item => item.AuthorId == me && item.Form!.LinkKey == key).SingleOrDefaultAsync(cancellationToken);
        if (draft is null)
            return new FoundFormDraft(null);

        HashSet<long> longTextIds = LongTextIdsOf(draft.Form!);
        List<SubmittedAnswer> answers = new();
        foreach (SubmittedAnswer answer in draft.ReadAnswers())
            answers.Add(answer.Text is { } text && longTextIds.Contains(answer.QuestionId) ? answer.WithText(await richText.NameForEditingAsync(text, cancellationToken)) : answer);

        return new FoundFormDraft(FormDraftView.From(draft, answers));
    }

    public async Task<long> SaveFormDraftAsync(SaveFormDraftForm form, CancellationToken cancellationToken)
    {
        if (session.IsAgent)
            throw new RefusedException(Refusal.UnknownForm);

        long projectId = await db.Forms.Where(item => item.LinkKey == form.Key).Select(item => (long?)item.ProjectId).SingleOrDefaultAsync(cancellationToken)
                         ?? throw new RefusedException(await db.Forms.WhyNoneAsync(form.Key, cancellationToken));
        long version = 0;
        await changes.ChangeOnProjectAsync(projectId, async () => version = await KeepAsync(form, cancellationToken), cancellationToken);
        return version;
    }

    public async Task DiscardFormDraftAsync(long formId, CancellationToken cancellationToken)
    {
        if (session.IsAgent || await db.Forms.Where(item => item.Id == formId).Select(item => (long?)item.ProjectId).SingleOrDefaultAsync(cancellationToken) is not { } projectId)
            return;

        await changes.ChangeOnProjectAsync(projectId, () => clearing.ClearAsync(DraftPlace.OfForm(formId), cancellationToken), cancellationToken);
    }

    /// <summary>Keeps or removes the caller's draft, with the project of the Form held; answers the version it stands at, or 0.</summary>
    private async Task<long> KeepAsync(SaveFormDraftForm save, CancellationToken cancellationToken)
    {
        long me = session.RequirePersonId();
        Form form = await db.Forms.AsNoTracking().WithQuestions().Include(item => item.Project).SingleOrDefaultAsync(item => item.LinkKey == save.Key, cancellationToken)
                    ?? throw new RefusedException(await db.Forms.WhyNoneAsync(save.Key, cancellationToken));
        Draft? draft = await db.Drafts.Include(item => item.Attachments).Of(me, DraftPlace.OfForm(form.Id)).SingleOrDefaultAsync(cancellationToken);
        if (draft is null && !form.IsTakingAnswers)
            throw new RefusedException(Refusal.FormClosed);

        List<SubmittedAnswer> given = [.. save.Answers, .. draft?.ReadAnswers().Where(answer => !save.QuestionIds.Contains(answer.QuestionId)) ?? []];
        TextLimit.OF_FORM_ANSWERS.RequireNotTooLongTogether(given.SelectMany(WordsOf));
        List<Attachment> uploads = await FindUploadsAsync(given, new UploadHolder(me, form.Id, draft?.Id), cancellationToken);
        FormFilling filling = new(OpenFormView.From(form, string.Empty), DateOnly.MinValue);
        filling.Restore(given);
        List<SubmittedAnswer> answers = Keep(filling, uploads.Select(file => file.Id).ToHashSet(), cancellationToken);
        if (answers.Count == 0)
        {
            if (draft is not null)
                await clearing.RemoveAsync(draft, cancellationToken);

            return 0;
        }

        if (draft is null && save.BaseVersion > 0)
            throw new RefusedException(Refusal.DraftGone);

        draft ??= db.Drafts.Add(Draft.In(DraftPlace.OfForm(form.Id), me)).Entity;
        HashSet<long> heldIds = answers.SelectMany(answer => answer.Files ?? []).Select(file => file.AttachmentId).OfType<long>().ToHashSet();
        foreach (Attachment dropped in draft.Attachments.Where(file => !heldIds.Contains(file.Id)).ToList())
            await clearing.ReleaseAsync(dropped, cancellationToken);

        foreach (Attachment file in uploads.Where(file => heldIds.Contains(file.Id)))
            file.Draft = draft;

        string content = JsonSerializer.Serialize(answers, RemoteJson.OPTIONS);
        if (content != draft.Answers)
        {
            (draft.Answers, draft.UpdatedAt) = (content, clock.GetUtcNow());
            draft.Version++;
        }

        return draft.Version;
    }

    /// <summary>What a draft keeps of <paramref name="filling" />: its answers, without the names of mentions and the files that are not among <paramref name="uploadIds" />.</summary>
    private List<SubmittedAnswer> Keep(FormFilling filling, HashSet<long> uploadIds, CancellationToken cancellationToken)
    {
        foreach (QuestionAnswer answer in filling.Answers)
        {
            answer.Text = TextLimit.OF_FORM_ANSWERS.Store(answer.Text, markdown, cancellationToken).Value;
            answer.Files = answer.Files.Where(file => file.AttachmentId is { } id ? uploadIds.Contains(id) : file.Url is not null).ToList();
        }

        return filling.ToKept();
    }

    /// <summary>The files among <paramref name="answers" /> that the caller uploaded for the Form and no other draft holds.</summary>
    private Task<List<Attachment>> FindUploadsAsync(IReadOnlyCollection<SubmittedAnswer> answers, UploadHolder holder, CancellationToken cancellationToken)
    {
        long[] ids = answers.SelectMany(answer => answer.Files ?? []).Select(file => file.AttachmentId).OfType<long>().Distinct().ToArray();
        return db.Attachments.Where(file => ids.Contains(file.Id) && file.IsDraft && file.FormId == holder.FormId && file.AddedById == holder.PersonId && (file.DraftId == null || file.DraftId == holder.DraftId))
            .ToListAsync(cancellationToken);
    }

    private static HashSet<long> LongTextIdsOf(Form form) => form.Questions.Where(question => question.Kind == FormQuestionKind.LongText).Select(question => question.Id).ToHashSet();

    /// <summary>Everything written in <paramref name="answer" />.</summary>
    private static IEnumerable<string> WordsOf(SubmittedAnswer answer) => (answer.Files ?? []).SelectMany(file => new[] { file.Name, file.Url ?? string.Empty }).Append(answer.Text ?? string.Empty);

    /// <summary>Who uploaded files, for which Form, and the draft that may hold them.</summary>
    private readonly record struct UploadHolder(long PersonId, long FormId, long? DraftId);
}
