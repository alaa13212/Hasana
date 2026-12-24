using System.Resources;
using Hasana.Application.Calendar;
using Hasana.Application.Forms;
using Hasana.Application.Localisation;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Forms;
using Hasana.Domain.Localisation;
using Hasana.Domain.Positions;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Forms;

internal sealed class FormService(
    HasanaDbContext db,
    IWorkChanges changes,
    IProjectAccess projects,
    IProjectActivityLog activity,
    IFormTasks formTasks,
    INewTaskMentions mentions,
    IRichText richText,
    IMarkdownText markdownText,
    IWorkingCalendarService calendar,
    ICurrentSession session,
    IPageLanguage pageLanguage,
    TimeProvider clock) : IFormService
{
    private const string NAME_QUESTION_KEY = "WhatDoYouNeed";
    private const string DATE_QUESTION_KEY = "WhenDoYouNeedIt";

    private static readonly ResourceManager STRINGS = new(typeof(FormStrings));

    public async Task<ProjectForms> GetFormsAsync(long projectId, CancellationToken cancellationToken)
    {
        Project project = await projects.RequireReadAsync(projectId, cancellationToken);
        bool canChange = await CanChangeAsync(project, cancellationToken);
        IQueryable<Form> shown = db.Forms.Where(form => form.ProjectId == projectId);
        if (!canChange)
            shown = shown.Where(form => form.IsOpen && project.IsTakingFormAnswers);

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
        await RequireChangeAsync(await ReadProjectAsync(await FindProjectIdAsync(formId, cancellationToken), cancellationToken), cancellationToken);
        Form form = await db.Forms.AsNoTracking().Include(item => item.Questions).Include(item => item.Project.Team).SingleAsync(item => item.Id == formId, cancellationToken);
        return FormBuilderView.From(new FormBuilderReadout(form, await richText.NameForEditingAsync(form.Introduction, cancellationToken), InPageLanguage(DATE_QUESTION_KEY)));
    }

    public async Task<IReadOnlyList<long>> SaveFormAsync(FormContentForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        if (!Form.AreQuestionsValid(form.Questions.Select(question => question.ToShape()).ToList()))
            throw new RefusedException(Refusal.InvalidFormQuestions);

        IReadOnlyList<FormQuestion> asked = [];
        await ChangeFormAsync(form.FormId, saved =>
        {
            asked = Write(form, saved);
            if (!db.ChangeTracker.HasChanges())
                return;

            saved.Version++;
            Record(saved, ProjectActivityKind.FormChanged);
        }, cancellationToken);
        return asked.Select(question => question.Id).ToList();
    }

    public Task SetOpenAsync(FormOpenForm form, CancellationToken cancellationToken) =>
        ChangeFormAsync(form.FormId, changed =>
        {
            if (changed.IsOpen == form.IsOpen)
                return;

            changed.IsOpen = form.IsOpen;
            Record(changed, form.IsOpen ? ProjectActivityKind.FormOpened : ProjectActivityKind.FormClosed);
        }, cancellationToken);

    public async Task<OpenFormView> GetOpenFormAsync(long formId, CancellationToken cancellationToken)
    {
        Form form = await FindOpenAsync(formId, cancellationToken);
        return OpenFormView.From(form, await richText.RenderAsync(form.Introduction, cancellationToken));
    }

    public async Task<SentForm> SendAsync(FormSubmission submission, CancellationToken cancellationToken)
    {
        long projectId = await FindProjectIdAsync(submission.FormId, cancellationToken);
        DateOnly today = (await calendar.ReadCalendarAsync(clock, cancellationToken)).Today;
        SentForm? sent = null;
        await changes.ChangeTogetherAsync(async () =>
        {
            await changes.ChangeOnProjectAsync(projectId, async () =>
            {
                Form form = await FindOpenAsync(submission.FormId, cancellationToken);
                if (form.Version != submission.Version)
                    throw new RefusedException(Refusal.FormChanged);

                FormFilling filling = new(OpenFormView.From(form, string.Empty), today);
                if (filling.Receive(submission.Answers) is { Count: > 0 } refused)
                    throw new AnswersRefusedException(refused);

                sent = new SentForm(await formTasks.MakeAsync(form, filling, cancellationToken), form.AfterSending);
            }, cancellationToken);
            await mentions.SettleAsync([sent!.TaskId], cancellationToken);
        }, cancellationToken);
        return sent!;
    }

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
    private string InPageLanguage(string key) => STRINGS.GetString(key, (pageLanguage.Current ?? Language.WORKSPACE_DEFAULT).CreateCulture())!;

    /// <summary>Gives <paramref name="form" /> the texts and questions of <paramref name="content" />; a question whose id the Form does not have is a new one.</summary>
    private IReadOnlyList<FormQuestion> Write(FormContentForm content, Form form)
    {
        form.Name = content.Name.Trim();
        form.AfterSending = content.AfterSending.Trim();
        form.Introduce(TextLimit.OF_FORM_INTRODUCTION.Store(content.Introduction, markdownText));
        Dictionary<long, FormQuestion> left = form.Questions.ToDictionary(question => question.Id);
        List<FormQuestion> asked = new();
        foreach (FormQuestionForm wanted in content.Questions)
        {
            if (wanted.Id is not { } id || !left.Remove(id, out FormQuestion? question))
            {
                question = new FormQuestion();
                form.Questions.Add(question);
            }

            question.Kind = wanted.Kind;
            question.Fills = wanted.Fills;
            question.Label = wanted.Label.ReplaceLineEndings(" ").Trim();
            question.HelpText = wanted.HelpText.Trim();
            question.IsRequired = wanted.IsRequired;
            asked.Add(question);
        }

        db.FormQuestions.RemoveRange(left.Values);
        PositionedList.Number(asked);
        return asked;
    }

    /// <summary>Changes a Form the caller may change, holding its project.</summary>
    private async Task ChangeFormAsync(long formId, Action<Form> change, CancellationToken cancellationToken)
    {
        long projectId = await FindProjectIdAsync(formId, cancellationToken);
        await changes.ChangeOnProjectAsync(projectId, async () =>
        {
            await RequireChangeAsync(await ReadProjectAsync(projectId, cancellationToken), cancellationToken);
            change(await db.Forms.Include(form => form.Questions).SingleOrDefaultAsync(form => form.Id == formId, cancellationToken) ?? throw new RefusedException(Refusal.UnknownForm));
        }, cancellationToken);
    }

    /// <summary>The Form with <paramref name="formId" />, its project and its questions, while it takes answers.</summary>
    private async Task<Form> FindOpenAsync(long formId, CancellationToken cancellationToken)
    {
        Form form = await db.Forms.AsNoTracking().Include(item => item.Project).Include(item => item.Questions).SingleOrDefaultAsync(item => item.Id == formId, cancellationToken)
                    ?? throw new RefusedException(Refusal.UnknownForm);
        return form.IsOpen && form.Project.IsTakingFormAnswers ? form : throw new RefusedException(Refusal.FormClosed);
    }

    private async Task<long> FindProjectIdAsync(long formId, CancellationToken cancellationToken) =>
        await db.Forms.Where(form => form.Id == formId).Select(form => (long?)form.ProjectId).SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.UnknownForm);

    /// <summary>The project of a Form; refuses with <see cref="Refusal.UnknownForm" /> unless the caller may read it.</summary>
    private async Task<Project> ReadProjectAsync(long projectId, CancellationToken cancellationToken)
    {
        try
        {
            return await projects.RequireReadAsync(projectId, cancellationToken);
        }
        catch (RefusedException refused) when (refused.Reason == Refusal.UnknownProject)
        {
            throw new RefusedException(Refusal.UnknownForm);
        }
    }

    private async Task RequireChangeAsync(Project project, CancellationToken cancellationToken)
    {
        if (!await CanChangeAsync(project, cancellationToken))
            throw new RefusedException(Refusal.FormChangeNotAllowed);
    }

    private async Task<bool> CanChangeAsync(Project project, CancellationToken cancellationToken) =>
        !session.IsAgent && await projects.CanDispatchAsync(project.TeamId, cancellationToken);

    private void Record(Form form, ProjectActivityKind kind) => activity.Record(form.ProjectId, new ProjectActivityChange(kind) { ToLabelOrName = form.Name });
}
