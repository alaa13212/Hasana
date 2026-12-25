using Hasana.Application.Calendar;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Forms;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Forms;

internal sealed class FormSubmissions(
    HasanaDbContext db,
    IWorkChanges changes,
    IFormTasks formTasks,
    INewTaskMentions mentions,
    IWorkingCalendarService calendar,
    IChangeActor actor,
    TimeProvider clock) : IFormSubmissions
{
    public async Task<SentForm> SendAsync(FormSubmission submission, SentContact? contact, CancellationToken cancellationToken)
    {
        TextLimit.OF_FORM_ANSWERS.RequireNotTooLongTogether(submission.Answers.Select(answer => answer.Text ?? string.Empty));
        long projectId = await db.Forms.Where(form => form.LinkKey == submission.Key).Select(form => (long?)form.ProjectId).SingleOrDefaultAsync(cancellationToken)
                         ?? throw new RefusedException(contact is null ? Refusal.UnknownForm : Refusal.FormClosed);
        if (contact is not null)
        {
            actor.ActAs(SystemActor.OUTSIDE);
            submission.RemoveHasanaLinks(cancellationToken);
        }

        DateOnly today = (await calendar.ReadCalendarAsync(clock, cancellationToken)).Today;
        SentForm? sent = null;
        await changes.ChangeTogetherAsync(async () =>
        {
            await changes.ChangeOnProjectAsync(projectId, async () =>
            {
                Form form = contact is null ? await db.Forms.FindOpenAsync(submission.Key, cancellationToken) : await db.FindPublicFormAsync(submission.Key, cancellationToken);
                if (form.Version != submission.Version)
                    throw new RefusedException(Refusal.FormChanged);

                SenderContact? sender = contact is null ? null : Receive(contact, form);
                FormFilling filling = new(OpenFormView.From(form, string.Empty), today);
                if (filling.Receive(submission.Answers) is { Count: > 0 } refused)
                    throw new AnswersRefusedException(refused);

                sent = new SentForm(await formTasks.MakeAsync(form, new FormContent(filling, sender), cancellationToken), form.AfterSending);
            }, cancellationToken);
            if (contact is null)
                await mentions.SettleAsync([sent!.TaskId], cancellationToken);
        }, cancellationToken);
        return sent!;
    }

    /// <summary>The name and email of <paramref name="contact" /> that <paramref name="form" /> asks for; refuses one that is missing or wrong.</summary>
    private static SenderContact Receive(SentContact contact, Form form)
    {
        SenderContact sender = new(form.NameAsk, form.EmailAsk);
        sender.Take(contact);
        RefusalRules.Enforce(sender);
        return sender;
    }
}
