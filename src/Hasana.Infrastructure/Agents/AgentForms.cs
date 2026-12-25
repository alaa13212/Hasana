using Hasana.Application.Agents;
using Hasana.Application.Attachments;
using Hasana.Application.Calendar;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Application.Visibility;
using Hasana.Domain.Forms;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentForms(
    HasanaDbContext db,
    IWorkChanges changes,
    IFormService forms,
    ITaskFormService taskForms,
    IAgentAttachments attachments,
    IVisibility visibility,
    IRichText richText,
    IWorkingCalendarService calendar,
    TimeProvider clock) : IAgentForms
{
    /// <summary>The attachment id that stands for a file not stored yet.</summary>
    private const long NOT_STORED_ID = 0;

    public async Task<IReadOnlyList<AgentForm>> ListAsync(long? projectId, long? teamId, CancellationToken cancellationToken)
    {
        IReadOnlyList<OfferedForm> offered = projectId is null || teamId is not null ? await forms.GetOfferedFormsAsync(new OfferedFormsQuery { TeamId = teamId }, cancellationToken) : [];
        if (projectId is not { } id)
            return offered.Select(AgentForm.From).ToList();

        ProjectForms read = await forms.GetFormsAsync(id, cancellationToken);
        return read.Forms.Where(form => read.Project.IsTakingAnswers && form.IsOpen && (teamId is null || offered.Any(item => item.Id == form.Id)))
            .Select(form => AgentForm.From(form, read.Project)).ToList();
    }

    public async Task<AgentFormDetail> GetAsync(AgentFormQuery query, CancellationToken cancellationToken)
    {
        Guid key = query.FormId is { } formId ? await FindKeyAsync(formId, cancellationToken) : query.Key ?? throw new RefusedException(Refusal.UnknownForm);
        OpenFormView form = await OpenAsync(key, query.TaskId, cancellationToken);
        string introduction = await db.Forms.Where(item => item.Id == form.Id).Select(item => item.Introduction).SingleAsync(cancellationToken);
        return AgentFormDetail.From(form, await richText.NameForAgentAsync(introduction, isAddressKept: true, cancellationToken));
    }

    public async Task<SentForm> SendAsync(AgentFormSending sending, CancellationToken cancellationToken)
    {
        IReadOnlyList<AgentFormAnswer> answers = sending.Answers ?? [];
        AgentList.RequireWithinLimits(new AgentList(nameof(sending.Answers), answers.Count));
        foreach (AgentFormAnswer answer in answers)
        {
            AgentList.RequireWithinLimits(new AgentList(nameof(answer.OptionIds), answer.OptionIds?.Count), new AgentList(nameof(answer.Files), answer.Files?.Count),
                new AgentList(nameof(answer.Links), answer.Links?.Count));
        }

        (long formId, IReadOnlySet<long> givenIds) = await RequireAcceptedAsync(sending, answers, cancellationToken);
        List<DecodedAnswer> decoded = new();
        foreach (AgentFormAnswer answer in answers.Where(answer => givenIds.Contains(answer.QuestionId)))
            decoded.Add(new DecodedAnswer(answer, await attachments.DecodeAsync(answer.Files ?? [], cancellationToken)));

        SentForm? sent = null;
        await changes.ChangeTogetherAsync(async () =>
        {
            FormSubmission submission = new() { Key = sending.Key, Version = sending.Version };
            foreach ((AgentFormAnswer answer, IReadOnlyList<DecodedFile> files) in decoded)
            {
                IReadOnlyList<long> ids = await attachments.StoreAsync(new AttachmentPlace { FormId = formId }, files, cancellationToken);
                submission.Answers.Add(answer.ToSubmitted(files.Zip(ids, (file, id) => new AnswerFile(file.Name, id))));
            }

            sent = sending.TaskId is { } taskId
                ? await taskForms.SendAsync(new TaskFormSubmission { TaskId = taskId, Answers = submission, HasConfirmedReaders = sending.HasConfirmedReaders }, cancellationToken)
                : await forms.SendAsync(submission, cancellationToken);
        }, cancellationToken);
        return sent!;
    }

    /// <summary>
    ///     The id of the Form and those of the questions that show and are answered, once the Form takes <paramref name="answers" />; refuses one changed since, answers that are missing or wrong, and more
    ///     readers of the task that are not confirmed.
    /// </summary>
    private async Task<(long FormId, IReadOnlySet<long> GivenIds)> RequireAcceptedAsync(AgentFormSending sending, IReadOnlyList<AgentFormAnswer> answers, CancellationToken cancellationToken)
    {
        OpenFormView form = await OpenAsync(sending.Key, sending.TaskId, cancellationToken);
        if (form.Version != sending.Version)
            throw new RefusedException(Refusal.FormChanged);

        FormFilling filling = new(form, (await calendar.ReadCalendarAsync(clock, cancellationToken)).Today);
        filling.Accept(answers.Select(answer => answer.ToSubmitted((answer.Files ?? []).Select(file => new AnswerFile(file.Name, NOT_STORED_ID)))).ToList());
        if (form.Task is { HasMoreReaders: true } && !sending.HasConfirmedReaders)
            throw new RefusedException(Refusal.MoreReadersNotConfirmed);

        return (form.Id, filling.Answers.Where(answer => answer.IsGiven).Select(answer => answer.Question.Id).ToHashSet());
    }

    private Task<OpenFormView> OpenAsync(Guid key, long? taskId, CancellationToken cancellationToken) =>
        taskId is { } id ? taskForms.GetFormAsync(new TaskFormQuery { TaskId = id, Key = key }, cancellationToken) : forms.GetOpenFormAsync(key, cancellationToken);

    /// <summary>The key of the link of the Form with <paramref name="formId" />; refuses with <see cref="Refusal.UnknownForm" /> unless the caller may see it named.</summary>
    private async Task<Guid> FindKeyAsync(long formId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await db.Forms.Where(Form.IsNamedTo(scope)).Where(form => form.Id == formId).Select(form => (Guid?)form.LinkKey).SingleOrDefaultAsync(cancellationToken)
               ?? throw new RefusedException(Refusal.UnknownForm);
    }

    /// <summary>An answer with its files decoded.</summary>
    private readonly record struct DecodedAnswer(AgentFormAnswer Answer, IReadOnlyList<DecodedFile> Files);
}
