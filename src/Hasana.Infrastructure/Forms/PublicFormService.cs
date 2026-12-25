using Hasana.Application.Calendar;
using Hasana.Application.Forms;
using Hasana.Application.SignIn;
using Hasana.Domain.Calendar;
using Hasana.Domain.Forms;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;

namespace Hasana.Infrastructure.Forms;

internal sealed class PublicFormService(
    HasanaDbContext db,
    IFormSubmissions submissions,
    IRichText richText,
    IWorkingCalendarService calendar,
    ICurrentSession session) : IPublicFormService
{
    public async Task<PublicFormView> GetPublicFormAsync(Guid key, CancellationToken cancellationToken)
    {
        Form form = await db.FindPublicFormAsync(key, cancellationToken);
        CalendarSettings settings = await calendar.GetCalendarSettingsAsync(cancellationToken);
        return PublicFormView.From(new PublicFormReadout(form, await richText.RenderForOutsideAsync(form.Introduction, cancellationToken), settings));
    }

    public async Task<PublicFormReceipt> SendPublicFormAsync(PublicFormSubmission submission, CancellationToken cancellationToken)
    {
        SentForm sent = await submissions.SendAsync(submission.Answers, session.PersonId is null ? submission.Contact ?? new SentContact(null, null) : null, cancellationToken);
        return new PublicFormReceipt(sent.AfterSending);
    }
}
