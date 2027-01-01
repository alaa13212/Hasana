using Hasana.Application.Filtering;
using Hasana.Application.Forms;
using Hasana.Domain.Forms;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the tests of Forms do again and again with <paramref name="cast" />.</summary>
internal sealed class FormCast(ArtTeamCast cast)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>An optional question to add to a Form.</summary>
    public static FormQuestionForm Question(FormQuestionKind kind, string label)
    {
        FormQuestionForm question = FormQuestionForm.New(kind);
        question.Label = label;
        return question;
    }

    /// <summary>The optional question <paramref name="asked" /> with the words of its <paramref name="options" />.</summary>
    public static FormQuestionForm Choice((FormQuestionKind Kind, string Label) asked, params string[] options)
    {
        FormQuestionForm question = Question(asked.Kind, asked.Label);
        question.Options = options.Select(name => FormOptionForm.New() with { Name = name }).ToList();
        return question;
    }

    /// <summary><paramref name="question" />, showing only when one of the options at some places of an earlier question is picked, as <paramref name="condition" /> says.</summary>
    public static FormQuestionForm ShownFor(FormQuestionForm question, (FormQuestionForm Earlier, int[] Places) condition)
    {
        question.DependsOn = condition.Earlier.Key;
        question.ShownFor = condition.Places.Select(place => condition.Earlier.Options[place].Key).ToList();
        return question;
    }

    /// <summary>Picks the options at <paramref name="places" /> as the answer.</summary>
    public static void Pick(QuestionAnswer answer, params int[] places) => answer.Picked = places.Select(place => answer.Question.Options[place].Id).ToList();

    /// <summary>The filter of one condition on the Forms a task came through.</summary>
    public static FilterGroup Where(FilterOperator filterOperator, params long[] forms) =>
        new() { Conditions = [new FilterCondition { Field = FilterField.Form, Operator = filterOperator, Values = forms.Select(form => $"{form}").ToList() }] };

    /// <summary>The filter of tasks no Form made or was filled in on, or of the others for <see cref="FilterOperator.IsNot" />.</summary>
    public static FilterGroup WhereNone(FilterOperator filterOperator) => new() { Conditions = [new FilterCondition { Field = FilterField.Form, Operator = filterOperator, HasNone = true }] };

    /// <summary>A required question to add to a Form.</summary>
    public static FormQuestionForm RequiredQuestion(FormQuestionKind kind, string label)
    {
        FormQuestionForm question = Question(kind, label);
        question.IsRequired = true;
        return question;
    }

    /// <summary>The Forms as <paramref name="member" /> calls them.</summary>
    public IFormService Of(TestWorkspace.Member member) => cast.Workspace.Server.Api<IFormService>(member.Browser);

    /// <summary>Has Dina make a Form, change its content as <paramref name="change" /> does, and open it.</summary>
    public async Task<long> OpenAsync(Action<FormContentForm>? change = null, long? projectId = null)
    {
        IFormService forms = Of(cast.Dina);
        long id = await forms.CreateFormAsync(new NewFormForm { ProjectId = projectId ?? cast.ProjectId, Name = "Banner request" }, Ct);
        if (change is not null)
            await ChangeAsync(id, change);

        await forms.SetAudienceAsync(new FormAudienceForm { FormId = id, Audience = FormAudience.Organisation }, Ct);
        return id;
    }

    /// <summary>Has Dina open a Form of that name as <see cref="OpenAsync" /> does and offer it.</summary>
    public async Task<long> OfferAsync(string name, long? projectId = null)
    {
        long id = await OpenAsync(content => content.Name = name, projectId);
        await Of(cast.Dina).SetOfferedAsync(new FormOfferForm { FormId = id, IsOffered = true }, Ct);
        return id;
    }

    /// <summary>Has Dina save the Form with its content changed as <paramref name="change" /> does.</summary>
    public async Task ChangeAsync(long formId, Action<FormContentForm> change)
    {
        FormContentForm content = FormContentForm.From(await Of(cast.Dina).GetFormAsync(formId, Ct));
        change(content);
        await Of(cast.Dina).SaveFormAsync(content, Ct);
    }

    /// <summary>The key of the Form's link, whoever may read the Form now, a deleted one's too.</summary>
    public async Task<Guid> KeyAsync(long formId)
    {
        await using HasanaDbContext db = cast.Workspace.OpenDatabase();
        return await db.Forms.IgnoreQueryFilters().Where(form => form.Id == formId).Select(form => form.LinkKey).SingleAsync(Ct);
    }

    /// <summary>The open Form as <paramref name="sender" /> finds it behind its link.</summary>
    public async Task<OpenFormView> ReadAsync(TestWorkspace.Member sender, long formId) => await Of(sender).GetOpenFormAsync(await KeyAsync(formId), Ct);

    /// <summary>Has Dina open the Form to <paramref name="audience" />.</summary>
    public Task SetAudienceAsync(long formId, FormAudience audience) => Of(cast.Dina).SetAudienceAsync(new FormAudienceForm { FormId = formId, Audience = audience }, Ct);

    /// <summary>The answers to the Form as its sender reads it now, the task named and the rest given by <paramref name="answer" />.</summary>
    public async Task<FormSubmission> AnswerAsync((TestWorkspace.Member Sender, long FormId, string Name) sent, Action<FormFilling>? answer = null)
    {
        FormFilling filling = new(await ReadAsync(sent.Sender, sent.FormId), DateOnly.MinValue);
        filling.AnswerFor(FormAnswerPlace.Name)!.Line = sent.Name;
        answer?.Invoke(filling);
        return filling.ToSubmission();
    }

    /// <summary>Sends the Form as <see cref="AnswerAsync" /> answers it, and answers the id of the task it made.</summary>
    public async Task<long> SendAsync((TestWorkspace.Member Sender, long FormId, string Name) sent, Action<FormFilling>? answer = null) =>
        (await Of(sent.Sender).SendAsync(await AnswerAsync(sent, answer), Ct)).TaskId;

    /// <summary>Fills an Offered form in on a task as <paramref name="filled" /> says, with the answers <paramref name="answer" /> gives.</summary>
    public async Task FillInAsync((TestWorkspace.Member Sender, long FormId, long TaskId) filled, Action<FormFilling>? answer = null)
    {
        ITaskFormService forms = cast.Workspace.Server.Api<ITaskFormService>(filled.Sender.Browser);
        FormFilling filling = new(await forms.GetFormAsync(new TaskFormQuery { TaskId = filled.TaskId, Key = await KeyAsync(filled.FormId) }, Ct), DateOnly.MinValue);
        answer?.Invoke(filling);
        await forms.SendAsync(new TaskFormSubmission { TaskId = filled.TaskId, Answers = filling.ToSubmission() }, Ct);
    }
}
