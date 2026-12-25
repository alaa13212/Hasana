using Hasana.Application.Calendar;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Comments;
using Hasana.Domain.Forms;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Mentions;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Tasks;
using Hasana.Infrastructure.Visibility;

namespace Hasana.Infrastructure.Forms;

internal sealed class TaskFormService(
    HasanaDbContext db,
    IWorkChanges changes,
    IFormTasks formTasks,
    IFormService forms,
    ITaskAccess tasks,
    ITaskHands hands,
    IFormRequirement requirement,
    ITaskReaders readers,
    IDescriptionMentions mentions,
    IRichText richText,
    IWorkingCalendarService calendar,
    IChangeActor actor,
    TimeProvider clock) : ITaskFormService
{
    public async Task<IReadOnlyList<OfferedForm>> GetAssignmentFormsAsync(AssignmentFormsQuery query, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(query.TaskId, cancellationToken);
        AssignmentPlacement placement = await hands.PlaceAsync(task, new AssignTaskForm { TaskId = task.Id, PersonId = query.PersonId, TeamId = query.TeamId }, cancellationToken);
        if (task.IsMilestone || placement.AssigneeId is not null || !task.WouldLandIn(placement.TeamId))
            return [];

        return await requirement.FindRequiredFormsAsync(task, placement, cancellationToken) is { Count: > 0 } required
            ? required
            : await forms.GetOfferedFormsAsync(new OfferedFormsQuery { TeamId = placement.TeamId }, cancellationToken);
    }

    public async Task<OpenFormView> GetFormAsync(TaskFormQuery query, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(query.TaskId, cancellationToken);
        Form form = await FindOfferedAsync(query.Key, cancellationToken);
        return OpenFormView.From(form, await richText.RenderAsync(form.Introduction, cancellationToken)).On(await ReadFilledAsync(task, form, cancellationToken));
    }

    public async Task<SentForm> SendAsync(TaskFormSubmission submission, CancellationToken cancellationToken)
    {
        FormSubmission answers = submission.Answers;
        TextLimit.OF_FORM_ANSWERS.RequireNotTooLongTogether(answers.Answers.Select(answer => answer.Text ?? string.Empty));
        long projectId = (await FindOfferedAsync(answers.Key, cancellationToken)).ProjectId;
        DateOnly today = (await calendar.ReadCalendarAsync(clock, cancellationToken)).Today;
        SentForm? sent = null;
        await changes.ChangeTogetherAsync(async () =>
        {
            await changes.ChangeTaskHomeAsync(new HomeKey(submission.TaskId, projectId), async task =>
            {
                Form form = await FindOfferedAsync(answers.Key, cancellationToken);
                if (form.Version != answers.Version)
                    throw new RefusedException(Refusal.FormChanged);

                if (task.IsMilestone)
                    throw new RefusedException(Refusal.MilestoneNotForIntake);

                if (actor.IsAgent && task.AssigneeTeamId is { } holdingId && holdingId != form.Project.TeamId)
                    throw new RefusedException(Refusal.AgentHandOffNotAllowed);

                FilledTask filled = await ReadFilledAsync(task, form, cancellationToken);
                if (filled.HasMoreReaders && !submission.HasConfirmedReaders)
                    throw new RefusedException(Refusal.MoreReadersNotConfirmed);

                FormFilling filling = new(OpenFormView.From(form, string.Empty).On(filled), today);
                filling.Accept(answers.Answers);
                await formTasks.FillInAsync(new TaskFilling(task, form, filling), cancellationToken);
                await hands.SendToIntakeAsync(task, new AssignTaskForm { TaskId = task.Id, PersonId = submission.PersonId, TeamId = form.Project.TeamId }, cancellationToken);
                sent = new SentForm(task.Id, form.AfterSending);
            }, cancellationToken);
            await mentions.SettleAsync(new DescribedItem(DescribedKind.Task, submission.TaskId), cancellationToken);
        }, cancellationToken);
        return sent!;
    }

    /// <summary>The Offered form whose link has <paramref name="key" />, read as an open one; refuses one that takes no answers or that its team does not offer.</summary>
    private async Task<Form> FindOfferedAsync(Guid key, CancellationToken cancellationToken)
    {
        Form form = await db.Forms.FindOpenAsync(key, cancellationToken);
        return form.IsOffered ? form : throw new RefusedException(Refusal.FormNotOffered);
    }

    private async Task<FilledTask> ReadFilledAsync(TaskItem task, Form form, CancellationToken cancellationToken) =>
        FilledTask.From(task, new FilledTaskReadout(actor.RequirePersonId(), await readers.WouldGainReadersAsync(task.Id, form.Project, cancellationToken)));
}
