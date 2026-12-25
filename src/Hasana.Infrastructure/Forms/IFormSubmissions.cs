using Hasana.Application.Forms;

namespace Hasana.Infrastructure.Forms;

/// <summary>Takes in the answers sent through Forms.</summary>
internal interface IFormSubmissions
{
    /// <summary>Makes the task <paramref name="submission" /> asks for, as the caller; refuses as <see cref="IFormService.SendAsync" /> says.</summary>
    Task<SentForm> SendAsCallerAsync(FormSubmission submission, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes an Outside request of <paramref name="submission" />, from someone without an account who typed <paramref name="contact" /> as their name and email, null for
    ///     none; refuses as <see cref="IPublicFormService" /> says.
    /// </summary>
    Task<SentForm> SendFromOutsideAsync(FormSubmission submission, SentContact? contact, CancellationToken cancellationToken);
}
