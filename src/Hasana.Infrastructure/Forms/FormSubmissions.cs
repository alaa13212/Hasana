using Hasana.Application.Calendar;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Application.Validation;
using Hasana.Domain.Drafts;
using Hasana.Domain.Forms;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Drafts;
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
    ISenderLimit senderLimit,
    IDraftClearing drafts,
    IWorkingCalendarService calendar,
    IChangeActor actor,
    TimeProvider clock) : IFormSubmissions
{
    private static readonly IReadOnlySet<long> NO_TAG_IDS = new HashSet<long>();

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
        Sender outsider = new(Refusal.FormClosed, () => db.FindPublicFormAsync(submission.Key, cancellationToken), form => Receive(contact, form)) { IsOutside = true };
        return SendAsync(submission, outsider, cancellationToken);
    }

    /// <summary>Makes the task <paramref name="submission" /> asks for, as <paramref name="sender" />.</summary>
    private async Task<SentForm> SendAsync(FormSubmission submission, Sender sender, CancellationToken cancellationToken)
    {
        TextLimit.OF_FORM_ANSWERS.RequireNotTooLongTogether(submission.Answers.Select(answer => answer.Text ?? string.Empty));
        long projectId = await db.Forms.Where(form => form.LinkKey == submission.Key).Select(form => (long?)form.ProjectId).SingleOrDefaultAsync(cancellationToken)
                         ?? throw new RefusedException(await db.Forms.WhyNoneAsync(submission.Key, cancellationToken) == Refusal.FormClosed ? Refusal.FormClosed : sender.UnknownLink);
        DateOnly today = (await calendar.ReadCalendarAsync(clock, cancellationToken)).Today;
        FormContent? read = null;
        if (sender.IsOutside)
        {
            OpenedForm first = await OpenAsync(submission, sender);
            await limits.RequireNotFullAsync(first.Form.Id, cancellationToken);
            read = ReadFromOutside(first, today, cancellationToken);
        }
        else
        {
            await senderLimit.RequirePlaceAsync((await OpenAsync(submission, sender)).Form.Id, cancellationToken);
        }

        SentForm? sent = null;
        await changes.ChangeOnProjectAsync(projectId, async () =>
        {
            OpenedForm opened = await OpenAsync(submission, sender);
            if (sender.IsOutside)
                await limits.TakePlaceAsync(opened.Form, cancellationToken);
            else
                await senderLimit.CountAsync(opened.Form, cancellationToken);

            FormContent content = read ?? new FormContent(Receive(opened, today));
            sent = new SentForm(await formTasks.MakeAsync(opened.Form, content, cancellationToken), opened.Form.AfterSending);
            await drafts.ClearAsync(DraftPlace.OfForm(opened.Form.Id), cancellationToken);
        }, cancellationToken);
        return sent!;
    }

    /// <summary>The Form as it is now, for <paramref name="sender" /> to send <paramref name="submission" /> through; refuses one they may not send, one changed since, and their contact when it is wrong.</summary>
    private static async Task<OpenedForm> OpenAsync(FormSubmission submission, Sender sender)
    {
        Form form = await sender.FindFormAsync();
        return form.Version == submission.Version ? new OpenedForm(form, submission.Answers, sender.ContactFor(form)) : throw new RefusedException(Refusal.FormChanged);
    }

    /// <summary>What someone without an account sends through <paramref name="opened" />, with its description read; refuses answers that are missing, wrong or too long.</summary>
    private static FormContent ReadFromOutside(OpenedForm opened, DateOnly today, CancellationToken cancellationToken)
    {
        ParseWork work = ParseWork.FromOutside(cancellationToken);
        FormFilling filling = Receive(opened with { Answers = opened.Answers.Untangled(opened.Form, work) }, today);
        FormSending sending = new(opened.Form, filling, opened.Contact!.Name, NO_TAG_IDS) { Contact = opened.Contact };
        FormDescription description = new(new FormOutcome(sending), work.IsOver ? ParseWork.FromOutside(cancellationToken) : work);
        return new FormContent(filling, opened.Contact) { Description = description };
    }

    /// <summary>The Form of <paramref name="opened" /> filled in with its answers; refuses those that are missing or wrong.</summary>
    private static FormFilling Receive(OpenedForm opened, DateOnly today)
    {
        FormFilling filling = new(OpenFormView.From(opened.Form, string.Empty), today);
        filling.Accept(opened.Answers);
        return filling;
    }

    /// <summary>The name and email of <paramref name="contact" /> that <paramref name="form" /> asks for; refuses one that is missing or wrong.</summary>
    private static SenderContact Receive(SentContact? contact, Form form)
    {
        SenderContact sender = new(form.NameAsk, form.EmailAsk);
        sender.Take(contact);
        RefusalRules.Enforce(sender);
        return sender;
    }

    /// <summary>A Form that takes answers, those sent through it, and the contact given to it; null for someone signed in.</summary>
    private readonly record struct OpenedForm(Form Form, IReadOnlyCollection<SubmittedAnswer> Answers, SenderContact? Contact);

    /// <summary>Who sends answers: what they are refused with when no Form has the link, how the Form is read for them, refusing one they may not send, and the contact they give it.</summary>
    private sealed record Sender(Refusal UnknownLink, Func<Task<Form>> FindFormAsync, Func<Form, SenderContact?> ContactFor)
    {
        public bool IsOutside { get; init; }
    }
}
