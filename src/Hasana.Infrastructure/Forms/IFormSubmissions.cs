using Hasana.Application.Forms;

namespace Hasana.Infrastructure.Forms;

/// <summary>Takes in the answers sent through Forms.</summary>
internal interface IFormSubmissions
{
    /// <summary>
    ///     Makes the task <paramref name="submission" /> asks for, as the caller. With <paramref name="contact" />, what someone without an account typed as their name and email,
    ///     it makes an Outside request instead, and refuses as <see cref="IPublicFormService" /> says.
    /// </summary>
    Task<SentForm> SendAsync(FormSubmission submission, SentContact? contact, CancellationToken cancellationToken);
}
