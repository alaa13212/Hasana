using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.Forms;

/// <summary>
///     Shows and takes in Public forms for people without an account, saying nothing of the project, team or task behind them. Both calls refuse with
///     <see cref="Refusal.FormClosed" /> a link that leads to no Form taking answers, and with <see cref="Refusal.FormNeedsSignIn" /> one to a Form that only people signed in may send.
/// </summary>
[RemoteService]
public interface IPublicFormService
{
    /// <summary>The Public form whose link has <paramref name="key" />.</summary>
    [AllowAnonymous]
    Task<PublicFormView> GetPublicFormAsync(Guid key, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes an Outside request of the answers, or the caller's own task when they are signed in, and refuses answers as <see cref="IFormService.SendAsync" /> does, and
    ///     a name or email that is missing or wrong.
    /// </summary>
    [AllowAnonymous]
    Task<PublicFormReceipt> SendPublicFormAsync(PublicFormSubmission submission, CancellationToken cancellationToken);
}
