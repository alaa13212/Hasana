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
using Hasana.Infrastructure.Turnstile;

namespace Hasana.Infrastructure.Forms;

internal sealed class PublicFormService(
    HasanaDbContext db,
    IFormSubmissions submissions,
    ISendingSums sums,
    IOutsideLimits limits,
    IRobotChecks robots,
    IOutsideFiles files,
    IRichText richText,
    IWorkingCalendarService calendar,
    ICurrentSession session,
    IAuthenticatorCodeGate authenticatorCodes) : IPublicFormService
{
    /// <summary>Whether the caller is not signed in.</summary>
    private bool IsOutside => session.PersonId is null;

    public async Task<PublicFormView> GetPublicFormAsync(Guid key, CancellationToken cancellationToken)
    {
        if (IsOutside)
            limits.CountRead();

        Form form = await db.FindPublicFormAsync(key, cancellationToken);
        if (IsOutside)
            await limits.RequireNotFullAsync(form.Id, cancellationToken);

        CalendarSettings settings = await calendar.GetCalendarSettingsAsync(cancellationToken);
        return PublicFormView.From(new PublicFormReadout(form, await richText.RenderForOutsideAsync(form.Introduction, cancellationToken), settings)
        {
            FileSizeLimit = await files.FindSizeLimitAsync(cancellationToken),
            TurnstileSiteKey = await robots.FindSiteKeyAsync(cancellationToken),
        });
    }

    public Task<SendingSum> GetSumAsync(CancellationToken cancellationToken)
    {
        if (IsOutside)
            limits.CountRead();

        return Task.FromResult(sums.Set());
    }

    public async Task<PublicFormReceipt> SendPublicFormAsync(PublicFormSubmission submission, CancellationToken cancellationToken)
    {
        if (IsOutside)
            return await SendFromOutsideAsync(submission, cancellationToken);

        if (await authenticatorCodes.MustAddAsync(cancellationToken))
            throw new RefusedException(Refusal.AuthenticatorCodeNotSet);

        return PublicFormReceipt.From(await submissions.SendAsCallerAsync(submission.Answers, cancellationToken));
    }

    private async Task<PublicFormReceipt> SendFromOutsideAsync(PublicFormSubmission submission, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(submission.HiddenAnswer))
            throw new RefusedException(Refusal.SendingNotChecked);

        await sums.UseAsync(submission.Sum, cancellationToken);
        await robots.RequirePassedAsync(submission.RobotCheck, cancellationToken);
        return PublicFormReceipt.From(await submissions.SendFromOutsideAsync(submission.Answers, submission.Contact, cancellationToken));
    }
}
