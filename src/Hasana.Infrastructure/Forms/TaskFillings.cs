using Hasana.Application.Calendar;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Domain.Forms;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Visibility;

namespace Hasana.Infrastructure.Forms;

internal sealed class TaskFillings(HasanaDbContext db, ITaskReaders readers, IWorkingCalendarService calendar, IChangeActor actor, TimeProvider clock) : ITaskFillings
{
    public async Task<Form> FindOfferedAsync(Guid key, CancellationToken cancellationToken)
    {
        Form form = await db.Forms.FindOpenAsync(key, cancellationToken);
        return form.IsOffered ? form : throw new RefusedException(Refusal.FormNotOffered);
    }

    public async Task<FilledTask> ReadFilledAsync(TaskItem task, Form form, CancellationToken cancellationToken) =>
        FilledTask.From(task, new FilledTaskReadout(actor.RequirePersonId(), await readers.WouldGainReadersAsync(task.Id, form.Project, cancellationToken)));

    public async Task<TaskFilling> AcceptAsync(TaskItem task, TaskFormSubmission submission, CancellationToken cancellationToken)
    {
        FormSubmission answers = submission.Answers;
        TextLimit.OF_FORM_ANSWERS.RequireNotTooLongTogether(answers.Answers.Select(answer => answer.Text ?? string.Empty));
        Form form = await FindOfferedAsync(answers.Key, cancellationToken);
        if (form.Version != answers.Version)
            throw new RefusedException(Refusal.FormChanged);

        if (task.IsMilestone)
            throw new RefusedException(Refusal.MilestoneNotForIntake);

        if (actor.IsAgent && task.AssigneeTeamId is { } holdingId && holdingId != form.Project.TeamId)
            throw new RefusedException(Refusal.AgentHandOffNotAllowed);

        FilledTask filled = await ReadFilledAsync(task, form, cancellationToken);
        FormFilling filling = new(OpenFormView.From(form, string.Empty).On(filled), (await calendar.ReadCalendarAsync(clock, cancellationToken)).Today);
        filling.Accept(answers.Answers);
        if (filled.HasMoreReaders && !submission.HasConfirmedReaders)
            throw new RefusedException(Refusal.MoreReadersNotConfirmed);

        return new TaskFilling(task, form, filling);
    }
}
