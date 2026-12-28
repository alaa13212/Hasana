using Hasana.Application.Agents;
using Hasana.Application.Attachments;
using Hasana.Application.Calendar;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Application.Visibility;
using Hasana.Domain.Forms;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Forms;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentForms(
    HasanaDbContext db,
    IFormService forms,
    ITaskFormService taskForms,
    ITaskAccess tasks,
    ITaskFillings fillings,
    ISenderLimit senderLimit,
    IAgentAttachments attachments,
    IVisibility visibility,
    IRichText richText,
    IWorkingCalendarService calendar,
    TimeProvider clock) : IAgentForms
{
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
        OpenFormView form = query.TaskId is { } taskId
            ? await taskForms.GetFormAsync(new TaskFormQuery { TaskId = taskId, Key = key }, cancellationToken)
            : await forms.GetOpenFormAsync(key, cancellationToken);
        string introduction = await db.Forms.Where(item => item.Id == form.Id).Select(item => item.Introduction).SingleAsync(cancellationToken);
        return AgentFormDetail.From(form, (await richText.NameAllForAgentAsync([introduction], isAddressKept: true, cancellationToken))[0]);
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
        await attachments.ChangeWithFilesAsync(decoded.SelectMany(answer => answer.Files).ToList(), async stored =>
        {
            FormSubmission submission = new() { Key = sending.Key, Version = sending.Version };
            Dictionary<FileIntake, StoredFile> storedBySource = stored.ToDictionary(file => file.Source);
            foreach ((AgentFormAnswer answer, IReadOnlyList<FileIntake> files) in decoded)
            {
                IReadOnlyList<long> ids = await attachments.AttachAsync(new AttachmentPlace { FormId = formId }, files.Select(file => storedBySource[file]).ToList(), cancellationToken);
                submission.Answers.Add(answer.ToSubmitted(files.Zip(ids, (file, id) => new AnswerFile(file.Name, id))));
            }

            sent = sending.TaskId is { } taskId
                ? await taskForms.SendAsync(new TaskFormSubmission { TaskId = taskId, Answers = submission, HasConfirmedReaders = sending.HasConfirmedReaders }, cancellationToken)
                : await forms.SendAsync(submission, cancellationToken);
        }, cancellationToken);
        return sent!;
    }

    /// <summary>
    ///     The id of the Form and those of the questions that show and are answered, once the Form takes <paramref name="answers" />; refuses one changed since, answers that are missing or wrong, and, on a
    ///     task, whatever <see cref="ITaskFillings.AcceptAsync" /> does.
    /// </summary>
    private async Task<(long FormId, IReadOnlySet<long> GivenIds)> RequireAcceptedAsync(AgentFormSending sending, IReadOnlyList<AgentFormAnswer> answers, CancellationToken cancellationToken)
    {
        FormSubmission submission = new() { Key = sending.Key, Version = sending.Version };
        submission.Answers.AddRange(answers.Select(answer => answer.ToSubmitted((answer.Files ?? []).Select(file => new AnswerFile(file.Name, IAgentAttachments.NOT_STORED_ID)))));
        if (sending.TaskId is { } taskId)
        {
            TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
            TaskFilling accepted = await fillings.AcceptAsync(task, new TaskFormSubmission { TaskId = taskId, Answers = submission, HasConfirmedReaders = sending.HasConfirmedReaders }, cancellationToken);
            return (accepted.Form.Id, GivenIn(accepted.Filling));
        }

        OpenFormView form = await forms.GetOpenFormAsync(sending.Key, cancellationToken);
        if (form.Version != sending.Version)
            throw new RefusedException(Refusal.FormChanged);

        await senderLimit.RequirePlaceAsync(form.Id, cancellationToken);
        FormFilling filling = new(form, (await calendar.ReadCalendarAsync(clock, cancellationToken)).Today);
        filling.Accept(submission.Answers);
        return (form.Id, GivenIn(filling));
    }

    private static HashSet<long> GivenIn(FormFilling filling) => filling.Answers.Where(answer => answer.IsGiven).Select(answer => answer.Question.Id).ToHashSet();

    /// <summary>The key of the link of the Form with <paramref name="formId" />; refuses with <see cref="Refusal.UnknownForm" /> unless the caller may see it named.</summary>
    private async Task<Guid> FindKeyAsync(long formId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await db.Forms.Where(Form.IsNamedTo(scope)).Where(form => form.Id == formId).Select(form => (Guid?)form.LinkKey).SingleOrDefaultAsync(cancellationToken)
               ?? throw new RefusedException(Refusal.UnknownForm);
    }

    /// <summary>An answer with its files decoded.</summary>
    private readonly record struct DecodedAnswer(AgentFormAnswer Answer, IReadOnlyList<FileIntake> Files);
}
