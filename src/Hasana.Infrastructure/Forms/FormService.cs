using Hasana.Application.Filtering;
using Hasana.Application.Forms;
using Hasana.Application.Localisation;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;
using Hasana.Domain.Localisation;
using Hasana.Domain.Positions;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Forms;

internal sealed class FormService(
    HasanaDbContext db,
    IWorkChanges changes,
    IProjectAccess projects,
    IProjectActivityLog activity,
    IFormSubmissions submissions,
    ICustomFieldService fields,
    IRichText richText,
    IMarkdownText markdownText,
    ICurrentSession session,
    IPageLanguage pageLanguage,
    MalwareScanSettings scanning) : IFormService
{
    private const string NAME_QUESTION_KEY = "WhatDoYouNeed";
    private const string DATE_QUESTION_KEY = "WhenDoYouNeedIt";

    public async Task<ProjectForms> GetFormsAsync(long projectId, CancellationToken cancellationToken)
    {
        Project project = await projects.RequireReadAsync(projectId, cancellationToken);
        bool canChange = await CanChangeAsync(project, cancellationToken);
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
            await RequireChangeAsync(project, cancellationToken);
            if (await db.Forms.CountAsync(item => item.ProjectId == project.Id, cancellationToken) >= Form.MAX_PER_PROJECT)
                throw new RefusedException(Refusal.TooManyForms);

            added = new Form { ProjectId = project.Id, Name = form.Name.Trim(), Questions = StartingQuestions() };
            db.Forms.Add(added);
            Record(added, ProjectActivityKind.FormMade);
        }, cancellationToken);
        return added!.Id;
    }

    public async Task<FormBuilderView> GetFormAsync(long formId, CancellationToken cancellationToken)
    {
        await RequireChangeAsync(formId, cancellationToken);
        Form form = await db.Forms.AsNoTracking().WithQuestions().Include(item => item.Project.Team).SingleAsync(item => item.Id == formId, cancellationToken);
        FormStartingWords words = new(InPageLanguage(NAME_QUESTION_KEY), InPageLanguage(DATE_QUESTION_KEY));
        return FormBuilderView.From(new FormBuilderReadout(form, await richText.NameForEditingAsync(form.Introduction, cancellationToken), words, await ReadPlacesAsync(form, cancellationToken),
            await db.Teams.OrderBy(team => team.Name).ThenBy(team => team.Id).Select(FilterChoice.FromItem<Team>()).ToListAsync(cancellationToken),
            await db.CanOpenFormsToAnyoneAsync(cancellationToken), scanning.IsEnabled));
    }

    public async Task<IReadOnlyList<SavedFormQuestion>> SaveFormAsync(FormContentForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await RequireChangeAsync(form.FormId, cancellationToken);
        StoredText introduction = TextLimit.OF_FORM_INTRODUCTION.Store(form.Introduction, markdownText, cancellationToken);
        IReadOnlyList<WrittenQuestion> written = [];
        await ChangeFormAsync(form.FormId, async saved =>
        {
            await RequireValidAsync(form, saved, cancellationToken);
            saved.Introduce(introduction);
            written = Write(form, saved);
            bool isContentChanged = db.ChangeTracker.HasChanges();
            bool isTargetChanged = await SendToAsync(form.Target, saved, cancellationToken);
            if (!isContentChanged && !isTargetChanged)
                return;

            saved.Version++;
            if (isContentChanged)
                Record(saved, ProjectActivityKind.FormChanged);
        }, cancellationToken);
        return written.Select(question => question.ToSaved()).ToList();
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

    public async Task<IReadOnlyList<OfferedForm>> GetOfferedFormsAsync(OfferedFormsQuery query, CancellationToken cancellationToken)
    {
        IQueryable<Form> offered = db.Forms.Where(Form.IS_OFFERED_AND_OPEN);
        if (query.TeamId is { } teamId)
            offered = offered.Where(form => form.Project.TeamId == teamId);

        return await offered.OrderBy(form => form.Project.Team.Name).ThenBy(form => form.Project.TeamId).ThenBy(form => form.Name).ThenBy(form => form.Id)
            .Select(OfferedForm.FROM_FORM).ToListAsync(cancellationToken);
    }

    public Task<bool> HasOfferedFormsAsync(CancellationToken cancellationToken) => db.Forms.AnyAsync(Form.IS_OFFERED_AND_OPEN, cancellationToken);

    public async Task<OpenFormView> GetOpenFormAsync(Guid key, CancellationToken cancellationToken)
    {
        Form form = await db.Forms.FindOpenAsync(key, cancellationToken);
        return OpenFormView.From(form, await richText.RenderAsync(form.Introduction, cancellationToken));
    }

    public Task<SentForm> SendAsync(FormSubmission submission, CancellationToken cancellationToken) => submissions.SendAsCallerAsync(submission, cancellationToken);

    /// <summary>The questions a new Form starts with, in the language of the page: what is needed, and when.</summary>
    private List<FormQuestion> StartingQuestions()
    {
        List<FormQuestion> questions =
        [
            new() { Kind = FormQuestionKind.ShortText, Fills = FormAnswerPlace.Name, Label = InPageLanguage(NAME_QUESTION_KEY), IsRequired = true },
            new() { Kind = FormQuestionKind.Date, Fills = FormAnswerPlace.RequestedDate, Label = InPageLanguage(DATE_QUESTION_KEY) },
        ];
        PositionedList.Number(questions);
        return questions;
    }

    /// <summary>The words <paramref name="key" /> names, in the language of the page.</summary>
    private string InPageLanguage(string key) => FormStrings.Get(key, pageLanguage.Current ?? Language.WORKSPACE_DEFAULT);

    /// <summary>Gives <paramref name="form" /> the plain texts, questions and section of <paramref name="content" />.</summary>
    private static IReadOnlyList<WrittenQuestion> Write(FormContentForm content, Form form)
    {
        form.Name = content.Name.Trim();
        form.AfterSending = content.AfterSending.Trim();
        form.SectionId = content.SectionId;
        form.NameAsk = content.NameAsk;
        form.EmailAsk = content.EmailAsk;
        return form.WriteQuestions(content);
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
        form.SendTo(target, owning.Id);
        if (form.Target == before)
            return false;

        if (form.Audience == FormAudience.Anyone && !form.Target.CanTakeFromAnyone)
            throw new RefusedException(Refusal.PublicFormTargetNotAllowed);

        string? intake = form.IsAssigningNobody ? null : owning.Name;
        if (form.IntakeTeamId is { } teamId)
            intake = await db.Teams.Where(team => team.Id == teamId).Select(team => team.Name).SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.UnknownTeam);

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
        content.Follow(offered);
        List<FormQuestionShape> shapes = content.Questions.Select(question => question.ToShape()).ToList();
        if (!Form.AreQuestionsValid(shapes, content.IsNamedByPattern) || (content.IsNamedByPattern && !content.HasValidNameParts))
            throw new RefusedException(Refusal.InvalidFormQuestions);

        if (!Form.AreConditionsValid(shapes))
            throw new RefusedException(Refusal.InvalidCondition);

        foreach (FormQuestionForm question in content.Questions.Where(question => question.CustomFieldId is not null))
        {
            CustomFieldSummary field = offered.FirstOrDefault(item => item.Id == question.CustomFieldId) ?? throw new RefusedException(Refusal.UnknownField);
            if (field.Kind != question.Kind.FieldKind() || question.Options.Any(option => field.Options.All(item => item.Id != option.FieldOptionId)))
                throw new RefusedException(Refusal.InvalidFormQuestions);
        }

        HashSet<long> tagIds = (await ReadTagsAsync(saved.ProjectId, cancellationToken)).Select(tag => tag.Id).ToHashSet();
        if (content.Questions.SelectMany(question => question.Options).Any(option => option.TagId is { } id && !tagIds.Contains(id)))
            throw new RefusedException(Refusal.UnknownTag);

        long[] sectionIds = content.Questions.Where(question => question.IsSectionPicker).SelectMany(question => question.Options).Select(option => option.SectionId)
            .Append(content.SectionId).OfType<long>().Distinct().ToArray();
        if (await db.Sections.CountAsync(section => section.ProjectId == saved.ProjectId && sectionIds.Contains(section.Id), cancellationToken) != sectionIds.Length)
            throw new RefusedException(Refusal.UnknownSection);
    }

    /// <summary>What the project of <paramref name="form" />, read with it, has for answers to fill.</summary>
    private async Task<FormTaskPlaces> ReadPlacesAsync(Form form, CancellationToken cancellationToken) =>
        new(await fields.GetProjectFieldsAsync(form.ProjectId, cancellationToken), await ReadTagsAsync(form.ProjectId, cancellationToken),
            await projects.CanWorkAsync(form.Project.TeamId, cancellationToken), form.Project.Visibility == ItemVisibility.Private)
        {
            Sections = await db.Sections.Where(section => section.ProjectId == form.ProjectId).OrderBy(section => section.Position).ThenBy(section => section.Id)
                .Select(FilterChoice.FromItem<Section>()).ToListAsync(cancellationToken),
        };

    /// <summary>The Tags the project with <paramref name="projectId" /> lists, and those it has taken off its list, by name.</summary>
    private async Task<IReadOnlyList<FormTag>> ReadTagsAsync(long projectId, CancellationToken cancellationToken) =>
        await db.Tags.Where(tag => tag.Listings.Any(listing => listing.ProjectId == projectId) || tag.FormerListings.Any(former => former.ProjectId == projectId))
            .OrderBy(tag => tag.Name.ToLower()).ThenBy(tag => tag.Id)
            .Select(FormTag.ListedBy(projectId))
            .ToListAsync(cancellationToken);

    /// <summary>Changes a Form the caller may change, holding its project.</summary>
    private async Task ChangeFormAsync(long formId, Func<Form, Task> change, CancellationToken cancellationToken)
    {
        long projectId = await FindProjectIdAsync(formId, cancellationToken);
        await changes.ChangeOnProjectAsync(projectId, async () =>
        {
            await RequireChangeAsync(await ReadProjectAsync(projectId, cancellationToken), cancellationToken);
            await change(await db.Forms.WithQuestions().SingleOrDefaultAsync(form => form.Id == formId, cancellationToken) ?? throw new RefusedException(Refusal.UnknownForm));
        }, cancellationToken);
    }

    private async Task<long> FindProjectIdAsync(long formId, CancellationToken cancellationToken) =>
        await db.Forms.Where(form => form.Id == formId).Select(form => (long?)form.ProjectId).SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.UnknownForm);

    /// <summary>The project of a Form; refuses with <see cref="Refusal.UnknownForm" /> unless the caller may read it.</summary>
    private async Task<Project> ReadProjectAsync(long projectId, CancellationToken cancellationToken)
    {
        Task<Project> read = projects.RequireReadAsync(projectId, cancellationToken);
        await read.RefuseUnknownProjectAsAsync(Refusal.UnknownForm);
        return await read;
    }

    /// <summary>Refuses unless the caller may change the Form with <paramref name="formId" />.</summary>
    private async Task RequireChangeAsync(long formId, CancellationToken cancellationToken) =>
        await RequireChangeAsync(await ReadProjectAsync(await FindProjectIdAsync(formId, cancellationToken), cancellationToken), cancellationToken);

    private async Task RequireChangeAsync(Project project, CancellationToken cancellationToken)
    {
        if (!await CanChangeAsync(project, cancellationToken))
            throw new RefusedException(Refusal.FormChangeNotAllowed);
    }

    private async Task<bool> CanChangeAsync(Project project, CancellationToken cancellationToken) =>
        !session.IsAgent && await projects.CanDispatchAsync(project.TeamId, cancellationToken);

    private void Record(Form form, ProjectActivityKind kind) => activity.Record(form.ProjectId, new ProjectActivityChange(kind) { ToLabelOrName = form.Name });
}
