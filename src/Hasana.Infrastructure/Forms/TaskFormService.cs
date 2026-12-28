using Hasana.Application.Forms;
using Hasana.Application.Tasks;
using Hasana.Domain.Comments;
using Hasana.Domain.Forms;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Mentions;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Tasks;

namespace Hasana.Infrastructure.Forms;

internal sealed class TaskFormService(
    IWorkChanges changes,
    IFormTasks formTasks,
    IFormService forms,
    ITaskAccess tasks,
    ITaskHands hands,
    IFormRequirement requirement,
    ITaskFillings fillings,
    ISenderLimit senderLimit,
    IDescriptionMentions mentions,
    IRichText richText) : ITaskFormService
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
        Form form = await fillings.FindOfferedAsync(query.Key, cancellationToken);
        return OpenFormView.From(form, await richText.RenderAsync(form.Introduction, cancellationToken)).On(await fillings.ReadFilledAsync(task, form, cancellationToken));
    }

    public async Task<SentForm> SendAsync(TaskFormSubmission submission, CancellationToken cancellationToken)
    {
        long projectId = (await fillings.FindOfferedAsync(submission.Answers.Key, cancellationToken)).ProjectId;
        SentForm? sent = null;
        await changes.ChangeTogetherAsync(async () =>
        {
            await changes.ChangeTaskHomeAsync(new HomeKey(submission.TaskId, projectId), async task =>
            {
                TaskFilling filled = await fillings.AcceptAsync(task, submission, cancellationToken);
                Form form = filled.Form;
                await senderLimit.CountAsync(form, cancellationToken);
                await formTasks.FillInAsync(filled, cancellationToken);
                await hands.SendToIntakeAsync(task, new AssignTaskForm { TaskId = task.Id, PersonId = submission.PersonId, TeamId = form.Project.TeamId }, cancellationToken);
                sent = new SentForm(task.Id, form.AfterSending);
            }, cancellationToken);
            await mentions.SettleAsync(new DescribedItem(DescribedKind.Task, submission.TaskId), cancellationToken);
        }, cancellationToken);
        return sent!;
    }
}
