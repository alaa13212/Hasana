using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Forms;

/// <summary>Makes a project's Forms, and turns what people send through them into tasks.</summary>
[RemoteService]
public interface IFormService
{
    /// <summary>
    ///     The Forms of a project the caller may read, in the order they were made: every one for whoever may change them, the open ones for anyone else, and
    ///     none for them while the project is completed or archived.
    /// </summary>
    [SecretAnswer]
    Task<ProjectForms> GetFormsAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>Makes a closed Form that asks what is needed and when, in the language of the page; answers its id.</summary>
    Task<long> CreateFormAsync(NewFormForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Copies a Form the caller may change into a project whose Forms they may change, closed and with a link of its own; answers the copy's id. In another project it fills the
    ///     Custom fields, Tags and sections that have the same names there, and lets go of the others.
    /// </summary>
    Task<long> CopyFormAsync(CopyFormForm form, CancellationToken cancellationToken);

    /// <summary>A Form as whoever may change it edits it.</summary>
    [SecretAnswer]
    Task<FormBuilderView> GetFormAsync(long formId, CancellationToken cancellationToken);

    /// <summary>Replaces the texts, questions and target of a Form, and how it asks for a name and email. Refuses with <see cref="Refusal.FormSavedMeanwhile" /> a change of an earlier save than the last.</summary>
    Task<SavedForm> SaveFormAsync(FormContentForm form, CancellationToken cancellationToken);

    /// <summary>A Form with <paramref name="form" /> as its content, as whoever fills it in would see it; saves nothing.</summary>
    Task<OpenFormView> PreviewFormAsync(FormContentForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Opens or closes a Form. To anyone, it refuses with <see cref="Refusal.PublicFormsOff" /> while the organisation does not allow that, and with
    ///     <see cref="Refusal.PublicFormTargetNotAllowed" /> when it sends to another team.
    /// </summary>
    Task SetAudienceAsync(FormAudienceForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Offers a Form as one of the request types of the team that owns its project, or takes it off them. Refuses with <see cref="Refusal.FormNotOfferable" />
    ///     one that sends to another team's Intake or to nobody.
    /// </summary>
    Task SetOfferedAsync(FormOfferForm form, CancellationToken cancellationToken);

    /// <summary>The Offered forms that take answers, by the name of their team and then their own, for anyone signed in.</summary>
    [SecretAnswer]
    Task<IReadOnlyList<OfferedForm>> GetOfferedFormsAsync(OfferedFormsQuery query, CancellationToken cancellationToken);

    /// <summary>Whether any team has an Offered form that takes answers.</summary>
    Task<bool> HasOfferedFormsAsync(CancellationToken cancellationToken);

    /// <summary>Gives a Form a new link and has the one before lead nowhere; answers the key of the new one.</summary>
    [SecretAnswer]
    Task<Guid> ReplaceLinkAsync(long formId, CancellationToken cancellationToken);

    /// <summary>
    ///     Deletes a Form with everyone's Drafts of it, which do not come back with it, leaving the tasks it made or was filled in on; its link says it takes no answers.
    /// </summary>
    Task DeleteFormAsync(long formId, CancellationToken cancellationToken);

    /// <summary>The open Form whose link has <paramref name="key" />, as anyone signed in fills it in; refuses with <see cref="Refusal.FormClosed" /> while it takes no answers or is deleted.</summary>
    [SecretAnswer]
    Task<OpenFormView> GetOpenFormAsync(Guid key, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes a task of the answers and sends it where the Form says. Refuses with <see cref="Refusal.FormChanged" /> answers to an
    ///     earlier version, with <see cref="Refusal.FormSentTooOften" /> a Form the person and their agents sent too many times within the last hour, on tasks too, and with an <see cref="AnswersRefusedException" /> answers that are missing or wrong.
    /// </summary>
    Task<SentForm> SendAsync(FormSubmission submission, CancellationToken cancellationToken);
}
