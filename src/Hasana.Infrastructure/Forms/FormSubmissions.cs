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
    IOutsideLimits limits,
    IWorkingCalendarService calendar,
    IChangeActor actor,
    TimeProvider clock) : IFormSubmissions
{
    public async Task<SentForm> SendAsCallerAsync(FormSubmission submission, CancellationToken cancellationToken)
    {
        Sender caller = new(Refusal.UnknownForm, () => db.Forms.FindOpenAsync(submission.Key, cancellationToken), _ => null);
        SentForm? sent = null;
        await changes.ChangeTogetherAsync(async () =>
        {
            sent = await SendAsync(submission, caller, cancellationToken);
            await mentions.SettleAsync([sent.TaskId], cancellationToken);
        }, cancellationToken);
        return sent!;
    }

    public Task<SentForm> SendFromOutsideAsync(FormSubmission submission, SentContact? contact, CancellationToken cancellationToken)
    {
        actor.ActAs(SystemActor.OUTSIDE);
        Sender outsider = new(Refusal.FormClosed, () => OpenToOutsideAsync(submission.Key, cancellationToken), form => Receive(contact, form));
        return SendAsync(submission, outsider, cancellationToken);
    }

    /// <summary>Makes the task <paramref name="submission" /> asks for, as <paramref name="sender" />.</summary>
    private async Task<SentForm> SendAsync(FormSubmission submission, Sender sender, CancellationToken cancellationToken)
    {
        TextLimit.OF_FORM_ANSWERS.RequireNotTooLongTogether(submission.Answers.Select(answer => answer.Text ?? string.Empty));
        long projectId = await db.Forms.Where(form => form.LinkKey == submission.Key).Select(form => (long?)form.ProjectId).SingleOrDefaultAsync(cancellationToken)
                         ?? throw new RefusedException(sender.UnknownLink);
        DateOnly today = (await calendar.ReadCalendarAsync(clock, cancellationToken)).Today;
        SentForm? sent = null;
        await changes.ChangeOnProjectAsync(projectId, async () =>
        {
            Form form = await sender.OpenAsync();
            if (form.Version != submission.Version)
                throw new RefusedException(Refusal.FormChanged);

            SenderContact? contact = sender.ContactFor(form);
            FormFilling filling = new(OpenFormView.From(form, string.Empty), today);
            if (filling.Receive(submission.Answers) is { Count: > 0 } refused)
                throw new AnswersRefusedException(refused);

            sent = new SentForm(await formTasks.MakeAsync(form, new FormContent(filling, contact), cancellationToken), form.AfterSending);
        }, cancellationToken);
        return sent!;
    }

    /// <summary>The Public form whose link has <paramref name="key" />, with a place taken for one more Outside request.</summary>
    private async Task<Form> OpenToOutsideAsync(Guid key, CancellationToken cancellationToken)
    {
        Form form = await db.FindPublicFormAsync(key, cancellationToken);
        await limits.TakePlaceAsync(form, cancellationToken);
        return form;
    }

    /// <summary>The name and email of <paramref name="contact" /> that <paramref name="form" /> asks for; refuses one that is missing or wrong.</summary>
    private static SenderContact Receive(SentContact? contact, Form form)
    {
        SenderContact sender = new(form.NameAsk, form.EmailAsk);
        sender.Take(contact);
        RefusalRules.Enforce(sender);
        return sender;
    }

    /// <summary>Who sends answers: what they are refused with when no Form has the link, how the Form is read for them, refusing one they may not send, and the contact they give it.</summary>
    private sealed record Sender(Refusal UnknownLink, Func<Task<Form>> OpenAsync, Func<Form, SenderContact?> ContactFor);
}
