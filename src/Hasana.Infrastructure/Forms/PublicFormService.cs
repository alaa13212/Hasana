using Hasana.Application.AuthenticatorCodes;
using Hasana.Application.Calendar;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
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
    ICurrentSession session,
    IAuthenticatorCodeGate authenticatorCodes) : IPublicFormService
{
    public async Task<PublicFormView> GetPublicFormAsync(Guid key, CancellationToken cancellationToken)
    {
        Form form = await db.FindPublicFormAsync(key, cancellationToken);
        CalendarSettings settings = await calendar.GetCalendarSettingsAsync(cancellationToken);
        return PublicFormView.From(new PublicFormReadout(form, await richText.RenderForOutsideAsync(form.Introduction, cancellationToken), settings));
    }

    public async Task<PublicFormReceipt> SendPublicFormAsync(PublicFormSubmission submission, CancellationToken cancellationToken)
    {
        if (session.PersonId is null)
            return PublicFormReceipt.From(await submissions.SendFromOutsideAsync(submission.Answers, submission.Contact, cancellationToken));

        if (await authenticatorCodes.MustAddAsync(cancellationToken))
            throw new RefusedException(Refusal.AuthenticatorCodeNotSet);

        return PublicFormReceipt.From(await submissions.SendAsCallerAsync(submission.Answers, cancellationToken));
    }
}
