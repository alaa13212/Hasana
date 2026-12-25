using Hasana.Application.Forms;
using Hasana.Application.Projects;
using Hasana.Application.Settings;
using Hasana.Domain.Forms;

namespace Hasana.Server.Apis.Tests;

/// <summary>Tests of Forms open to anyone with their link, sent by Nada, who has no account.</summary>
public abstract class PublicFormTestsBase(PostgresContainer postgres) : FormTestsBase(postgres)
{
    private protected const string NADA_EMAIL = "nada@client.example";

    private protected static readonly SentContact NADA = new("Nada Karim", NADA_EMAIL);

    /// <summary>Public forms as someone without an account calls them.</summary>
    private protected IPublicFormService Outside => Cast.Workspace.Server.Api<IPublicFormService>();

    private protected IOrganisationSettingsService Settings => Cast.Workspace.Server.Api<IOrganisationSettingsService>(Cast.Workspace.Admin.Browser);

    private protected async Task AllowAsync(bool isAllowed)
    {
        OrganisationSettingsForm form = (await Settings.GetAsync(Ct)).ToForm();
        form.CanOpenFormsToAnyone = isAllowed;
        await Settings.ChangeAsync(form, Ct);
    }

    /// <summary>Opens a Form as <see cref="FormCast.OpenAsync" /> does, to anyone, allowing that first.</summary>
    private protected async Task<long> OpenToAnyoneAsync(Action<FormContentForm>? change = null, long? projectId = null)
    {
        await AllowAsync(true);
        long id = await Forms.OpenAsync(change, projectId);
        await Forms.SetAudienceAsync(id, FormAudience.Anyone);
        return id;
    }

    /// <summary>The Public form filled in by Nada, the task named and the rest given by <paramref name="answer" />.</summary>
    private protected async Task<PublicFormSubmission> FillAsync(Guid key, Action<FormFilling>? answer = null)
    {
        PublicFormFilling filling = new(await Outside.GetPublicFormAsync(key, Ct), DateOnly.MinValue);
        filling.Contact.Take(NADA);
        filling.Answers.AnswerFor(FormAnswerPlace.Name)!.Line = "A banner";
        answer?.Invoke(filling.Answers);
        return filling.ToSubmission();
    }

    private protected async Task<PublicFormReceipt> SendAsync(long formId, Action<FormFilling>? answer = null) =>
        await SendFilledAsync(await FillAsync(await Forms.KeyAsync(formId), answer));

    /// <summary>Sends <paramref name="filled" /> as someone without an account whose browser works out a new sum for it.</summary>
    private protected async Task<PublicFormReceipt> SendFilledAsync(PublicFormSubmission filled)
    {
        filled.Sum = await SolveAsync();
        return await Outside.SendPublicFormAsync(filled, Ct);
    }

    private protected async Task<SumAnswer> SolveAsync() => await (await Outside.GetSumAsync(Ct)).SolveAsync();

    private protected async Task<IReadOnlyList<long>> TaskIdsAsync() =>
        (await Cast.Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = Cast.ProjectId }, Ct)).Sections.SelectMany(section => section.Tasks).Select(task => task.Id).ToList();
}
