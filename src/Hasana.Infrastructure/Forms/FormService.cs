using Hasana.Application.Filtering;
using Hasana.Application.Forms;
using Hasana.Application.Localisation;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Domain.Comments;
using Hasana.Domain.Forms;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Domain.Search;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Drafts;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Rules;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Forms;

internal sealed class FormService(
    HasanaDbContext db,
    IWorkChanges changes,
    IProjectAccess projects,
    IFormAccess access,
    IProjectActivityLog activity,
    IFormSubmissions submissions,
    IDraftClearing drafts,
    IRuleChecks rules,
    ICustomFieldService fields,
    IRichText richText,
    ITextPictures pictures,
    IMarkdownText markdownText,
    ICurrentSession session,
    IPageLanguage pageLanguage,
    MalwareScanSettings scanning,
    TimeProvider clock) : IFormService
{
    public async Task<ProjectForms> GetFormsAsync(long projectId, CancellationToken cancellationToken)
    {
        Project project = await projects.RequireReadAsync(projectId, cancellationToken);
        bool canChange = await access.CanChangeAsync(project, cancellationToken);
        IQueryable<Form> shown = db.Forms.Where(form => form.ProjectId == projectId);
        if (!canChange)
            shown = shown.Where(form => form.Audience != FormAudience.Nobody && project.IsTakingFormAnswers);

        return new ProjectForms(FormProject.From(project), canChange, await shown.OrderBy(form => form.Id).Select(FormSummary.FROM_FORM).ToListAsync(cancellationToken));
    }

    public async Task<long> CreateFormAsync(NewFormForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        Form? added = null;
        await changes.ChangeProjectAsReaderAsync(form.ProjectId, async project =>
        {
            await access.RequireChangeAsync(project, cancellationToken);
            added = await AddAsync(project, FormContentForm.ForNew(form.Name, FormStrings.StartingWords(pageLanguage)), cancellationToken);
        }, cancellationToken);
        return added!.Id;
    }

    public async Task<long> CopyFormAsync(CopyFormForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.RequireChangeAsync(form.FormId, cancellationToken);
        long ownId = await access.FindProjectIdAsync(form.FormId, cancellationToken);
        Form? copy = null;
        await changes.ChangeOnProjectsAsync(new[] { ownId, form.ProjectId }.Distinct().ToArray(), async () =>
        {
            await access.RequireChangeAsync(await access.ReadProjectAsync(ownId, cancellationToken), cancellationToken);
            Project other = await projects.RequireReadAsync(form.ProjectId, cancellationToken);
            await access.RequireChangeAsync(other, cancellationToken);
            Form original = await db.Forms.AsNoTracking().WithQuestions().Include(item => item.Project.Team).Include(item => item.SavedBy).SingleOrDefaultAsync(item => item.Id == form.FormId, cancellationToken)
                            ?? throw new RefusedException(Refusal.UnknownForm);
            FormContentForm content = FormContentForm.From(FormBuilderView.From(new FormBuilderReadout(original, string.Empty, default, FormTaskPlaces.NONE, [], false, false)));
            content.Name = form.Name;
            if (other.Id != ownId)
                content.Follow(new CopiedPlaces(await ReadPlacesAsync(original.Project, cancellationToken), await ReadPlacesAsync(other, cancellationToken)));

            copy = await AddAsync(other, content, cancellationToken);
            copy.SendTo(content.Target, other.TeamId);
            await changes.SaveSoFarAsync(cancellationToken);
            string introduction = await pictures.CopyAsync(new TextCopy(TextOwner.Form(original.Id), TextOwner.Form(copy.Id), original.Introduction), cancellationToken);
            copy.Introduce(StoredText.Of(introduction, markdownText, cancellationToken));
        }, cancellationToken);
        return copy!.Id;
    }

    public async Task<FormBuilderView> GetFormAsync(long formId, CancellationToken cancellationToken)
    {
        await access.RequireChangeAsync(formId, cancellationToken);
        Form form = await db.Forms.AsNoTracking().WithQuestions().Include(item => item.Project.Team).Include(item => item.SavedBy).Include(item => item.DeletedTeam).SingleAsync(item => item.Id == formId, cancellationToken);
        FormStartingWords words = FormStrings.StartingWords(pageLanguage);
        return FormBuilderView.From(new FormBuilderReadout(form, await richText.NameForEditingAsync(form.Introduction, cancellationToken), words, await ReadPlacesAsync(form.Project, cancellationToken),
            await db.Teams.OrderBy(team => team.Name).ThenBy(team => team.Id).Select(FilterChoice.FROM_TEAM).ToListAsync(cancellationToken),
            await db.CanOpenFormsToAnyoneAsync(cancellationToken), scanning.IsEnabled));
    }

    public async Task<SavedForm> SaveFormAsync(FormContentForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.RequireChangeAsync(form.FormId, cancellationToken);
        StoredText introduction = TextLimit.OF_FORM_INTRODUCTION.Store(form.Introduction, markdownText, cancellationToken);
        IReadOnlyList<WrittenQuestion> written = [];
        int saves = 0;
        await ChangeFormAsync(form.FormId, async saved =>
        {
            if (saved.Saves != form.Saves)
                throw new RefusedException(Refusal.FormSavedMeanwhile);

            await RequireValidAsync(form, saved, cancellationToken);
            saved.Introduce(TextLimit.OF_FORM_INTRODUCTION.RequireFitting(await pictures.OwnAsync(TextOwner.Form(saved.Id), introduction, cancellationToken)));
            written = saved.Write(form);
            bool isContentChanged = db.ChangeTracker.HasChanges();
            bool isTargetChanged = await SendToAsync(form.Target, saved, cancellationToken);
            if (isContentChanged || isTargetChanged)
            {
                saved.Version++;
                saved.MarkSaved(session.RequirePersonId(), clock.GetUtcNow());
            }

            if (isContentChanged)
                Record(saved, ProjectActivityKind.FormChanged);

            saves = saved.Saves;
            await pictures.FollowAsync(TextOwner.Form(saved.Id), cancellationToken);
        }, cancellationToken);
        return new SavedForm(saves, written.Select(question => question.ToSaved()).ToList());
    }

    public async Task<OpenFormView> PreviewFormAsync(FormContentForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        form.RequireSound();
        StoredText introduction = TextLimit.OF_FORM_INTRODUCTION.Store(form.Introduction, markdownText, cancellationToken);
        return OpenFormView.Of(form, await richText.RenderAsync(introduction.Value, cancellationToken));
    }

    public async Task SetAudienceAsync(FormAudienceForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await ChangeFormAsync(form.FormId, async changed =>
        {
            if (changed.Audience == form.Audience)
                return;

            if (form.Audience == FormAudience.Anyone)
                await RequireOpenableToAnyoneAsync(changed, cancellationToken);

            changed.Audience = form.Audience;
            Record(changed, form.Audience switch
            {
                FormAudience.Nobody => ProjectActivityKind.FormClosed,
                FormAudience.Organisation => ProjectActivityKind.FormOpened,
                FormAudience.Anyone => ProjectActivityKind.FormOpenedToAnyone,
                _ => throw new ArgumentOutOfRangeException(nameof(form), form.Audience, null),
            });
        }, cancellationToken);
    }

    public async Task<Guid> ReplaceLinkAsync(long formId, CancellationToken cancellationToken)
    {
        Guid key = Guid.Empty;
        await ChangeFormAsync(formId, changed =>
        {
            changed.ReplaceLink();
            key = changed.LinkKey;
            Record(changed, ProjectActivityKind.FormLinkReplaced);
            return Task.CompletedTask;
        }, cancellationToken);
        return key;
    }

    public Task SetOfferedAsync(FormOfferForm form, CancellationToken cancellationToken) =>
        ChangeFormAsync(form.FormId, changed =>
        {
            if (form.IsOffered && !changed.CanBeOffered)
                throw new RefusedException(Refusal.FormNotOfferable);

            if (changed.IsOffered == form.IsOffered)
                return Task.CompletedTask;

            changed.Offer(form.IsOffered);
            Record(changed, form.IsOffered ? ProjectActivityKind.FormOffered : ProjectActivityKind.FormTakenOffIntake);
            return Task.CompletedTask;
        }, cancellationToken);

    public Task DeleteFormAsync(long formId, CancellationToken cancellationToken) =>
        ChangeFormAsync(formId, async deleted =>
        {
            await drafts.RemoveOfFormAsync(formId, cancellationToken);
            deleted.Delete(session.RequirePersonId(), clock.GetUtcNow());
            Record(deleted, ProjectActivityKind.FormDeleted);
            await rules.QueueUsersAsync(new NamedThings(RuleThing.Form, [formId]), cancellationToken);
        }, cancellationToken);

    public async Task<IReadOnlyList<OfferedForm>> GetOfferedFormsAsync(OfferedFormsQuery query, CancellationToken cancellationToken) =>
        (await db.Forms.ListOfferedAsync(query.TeamId, cancellationToken)).Select(form => form.Told(markdownText)).ToList();

    public Task<bool> HasOfferedFormsAsync(CancellationToken cancellationToken) => db.Forms.AnyAsync(Form.IS_OFFERED_AND_OPEN, cancellationToken);

    public async Task<OpenFormView> GetOpenFormAsync(Guid key, CancellationToken cancellationToken)
    {
        Form form = await db.Forms.FindOpenAsync(key, cancellationToken);
        return OpenFormView.From(form, await richText.RenderAsync(form.Introduction, cancellationToken));
    }

    public Task<SentForm> SendAsync(FormSubmission submission, CancellationToken cancellationToken) => submissions.SendAsCallerAsync(submission, cancellationToken);

    /// <summary>Adds a closed Form with <paramref name="content" /> to <paramref name="project" />, which is held; refuses one more than a project may have.</summary>
    private async Task<Form> AddAsync(Project project, FormContentForm content, CancellationToken cancellationToken)
    {
        if (await db.Forms.CountAsync(item => item.ProjectId == project.Id, cancellationToken) >= Form.MAX_PER_PROJECT)
            throw new RefusedException(Refusal.TooManyForms);

        Form added = new() { ProjectId = project.Id };
        added.Write(content);
        added.MarkSaved(session.RequirePersonId(), clock.GetUtcNow());
        db.Forms.Add(added);
        Record(added, ProjectActivityKind.FormMade);
        return added;
    }

    /// <summary>
    ///     Has <paramref name="form" /> send to <paramref name="target" /> and records it, with the end of its offer; false when it does already. Refuses a team there is not, and any other team than
    ///     the project's for a Form open to anyone.
    /// </summary>
    private async Task<bool> SendToAsync(FormTarget target, Form form, CancellationToken cancellationToken)
    {
        FormTarget before = form.Target;
        bool isOffered = form.IsOffered;
        Team owning = await db.Projects.AsNoTracking().Where(project => project.Id == form.ProjectId).Select(project => project.Team).SingleAsync(cancellationToken);
        form.SendTo(target.After(before), owning.Id);
        if (form.Target == before)
            return false;

        if (form.IsAssigningNobody && before.IsNobody)
            return true;

        if (form.Audience == FormAudience.Anyone && !form.Target.CanTakeFromAnyone)
            throw new RefusedException(Refusal.PublicFormTargetNotAllowed);

        string? intake = form.IsAssigningNobody ? null : owning.Name;
        if (form.IntakeTeamId is { } teamId)
        {
            await db.RequireTeamInUseAsync(teamId, cancellationToken);
            intake = await db.Teams.Where(team => team.Id == teamId).Select(team => team.Name).SingleAsync(cancellationToken);
        }

        activity.Record(form.ProjectId, new ProjectActivityChange(ProjectActivityKind.FormTargetChanged) { FromLabelOrName = form.Name, ToLabelOrName = intake });
        if (isOffered && !form.IsOffered)
            Record(form, ProjectActivityKind.FormTakenOffIntake);

        return true;
    }

    /// <summary>Refuses unless <paramref name="form" /> may be opened to anyone: the organisation allows that, and it sends to no other team than the one that owns its project.</summary>
    private async Task RequireOpenableToAnyoneAsync(Form form, CancellationToken cancellationToken)
    {
        if (!await db.CanOpenFormsToAnyoneAsync(cancellationToken))
            throw new RefusedException(Refusal.PublicFormsOff);

        if (!form.Target.CanTakeFromAnyone)
            throw new RefusedException(Refusal.PublicFormTargetNotAllowed);
    }

    /// <summary>
    ///     Has the choices of <paramref name="content" /> that are linked to a Dropdown offer its options as they are now, and refuses questions, conditions and links that
    ///     do not hold together or name what the project of <paramref name="saved" /> does not have.
    /// </summary>
    private async Task RequireValidAsync(FormContentForm content, Form saved, CancellationToken cancellationToken)
    {
        IReadOnlyList<CustomFieldSummary> offered = await fields.GetProjectFieldsAsync(saved.ProjectId, cancellationToken);
        content.RequireValid(FormTaskPlaces.ToCheck(offered, await ReadTagsAsync(saved.ProjectId, cancellationToken)));
        long[] sectionIds = content.SectionIds();
        if (content.Target.RoleId is not null)
            throw new RefusedException(Refusal.UnknownTemplateRole);

        if (await db.Sections.CountAsync(section => section.ProjectId == saved.ProjectId && sectionIds.Contains(section.Id), cancellationToken) != sectionIds.Length)
            throw new RefusedException(Refusal.UnknownSection);
    }

    /// <summary>What <paramref name="project" /> has for answers to fill.</summary>
    private async Task<FormTaskPlaces> ReadPlacesAsync(Project project, CancellationToken cancellationToken) =>
        FormTaskPlaces.In(project, new FormTaskPlacesReadout(
            await fields.GetProjectFieldsAsync(project.Id, cancellationToken),
            await ReadTagsAsync(project.Id, cancellationToken),
            await db.Sections.Where(section => section.ProjectId == project.Id).OrderBy(section => section.Position).ThenBy(section => section.Id)
                .Select(FilterChoice.FromItem<Section>()).ToListAsync(cancellationToken),
            await projects.CanWorkAsync(project.TeamId, cancellationToken)));

    /// <summary>The Tags the project with <paramref name="projectId" /> lists, and those it has taken off its list, by name.</summary>
    private async Task<IReadOnlyList<FormTag>> ReadTagsAsync(long projectId, CancellationToken cancellationToken) =>
        await db.Tags.Where(tag => tag.Listings.Any(listing => listing.ProjectId == projectId) || tag.FormerListings.Any(former => former.ProjectId == projectId))
            .OrderBy(tag => tag.Name.ToLower()).ThenBy(tag => tag.Id)
            .Select(FormTag.ListedBy(projectId))
            .ToListAsync(cancellationToken);

    /// <summary>Changes a Form the caller may change, holding its project.</summary>
    private async Task ChangeFormAsync(long formId, Func<Form, Task> change, CancellationToken cancellationToken)
    {
        long projectId = await access.FindProjectIdAsync(formId, cancellationToken);
        await changes.ChangeOnProjectAsync(projectId, async () =>
        {
            await access.RequireChangeAsync(await access.ReadProjectAsync(projectId, cancellationToken), cancellationToken);
            await change(await db.Forms.WithQuestions().SingleOrDefaultAsync(form => form.Id == formId, cancellationToken) ?? throw new RefusedException(Refusal.UnknownForm));
        }, cancellationToken);
    }

    private void Record(Form form, ProjectActivityKind kind) => activity.Record(form.ProjectId, new ProjectActivityChange(kind) { ToLabelOrName = form.Name });
}
