using Hasana.Application.Forms;
using Hasana.Domain.Forms;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the tests of Forms do again and again with <paramref name="cast" />.</summary>
internal sealed class FormCast(ArtTeamCast cast)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>An optional question to add to a Form.</summary>
    public static FormQuestionForm Question(FormQuestionKind kind, string label) => new() { Kind = kind, Label = label };

    /// <summary>A required question to add to a Form.</summary>
    public static FormQuestionForm RequiredQuestion(FormQuestionKind kind, string label) => new() { Kind = kind, Label = label, IsRequired = true };

    /// <summary>The Forms as <paramref name="member" /> calls them.</summary>
    public IFormService Of(TestWorkspace.Member member) => cast.Workspace.Server.Api<IFormService>(member.Browser);

    /// <summary>Has Dina make a Form, change its content as <paramref name="change" /> does, and open it.</summary>
    public async Task<long> OpenAsync(Action<FormContentForm>? change = null, long? projectId = null)
    {
        IFormService forms = Of(cast.Dina);
        long id = await forms.CreateFormAsync(new NewFormForm { ProjectId = projectId ?? cast.ProjectId, Name = "Banner request" }, Ct);
        if (change is not null)
            await ChangeAsync(id, change);

        await forms.SetOpenAsync(new FormOpenForm { FormId = id, IsOpen = true }, Ct);
        return id;
    }

    /// <summary>Has Dina save the Form with its content changed as <paramref name="change" /> does.</summary>
    public async Task ChangeAsync(long formId, Action<FormContentForm> change)
    {
        FormContentForm content = FormContentForm.From(await Of(cast.Dina).GetFormAsync(formId, Ct));
        change(content);
        await Of(cast.Dina).SaveFormAsync(content, Ct);
    }

    /// <summary>The answers to the Form as its sender reads it now, the task named and the rest given by <paramref name="answer" />.</summary>
    public async Task<FormSubmission> AnswerAsync((TestWorkspace.Member Sender, long FormId, string Name) sent, Action<FormFilling>? answer = null)
    {
        FormFilling filling = new(await Of(sent.Sender).GetOpenFormAsync(sent.FormId, Ct), DateOnly.MinValue);
        filling.AnswerFor(FormAnswerPlace.Name)!.Line = sent.Name;
        answer?.Invoke(filling);
        return filling.ToSubmission();
    }

    /// <summary>Sends the Form as <see cref="AnswerAsync" /> answers it, and answers the id of the task it made.</summary>
    public async Task<long> SendAsync((TestWorkspace.Member Sender, long FormId, string Name) sent, Action<FormFilling>? answer = null) =>
        (await Of(sent.Sender).SendAsync(await AnswerAsync(sent, answer), Ct)).TaskId;
}
