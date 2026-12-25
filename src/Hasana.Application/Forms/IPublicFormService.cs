using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.Forms;

/// <summary>
///     Shows and takes in Public forms for people without an account, saying nothing of the project, team or task behind them. Both calls refuse someone without an account with
///     <see cref="Refusal.FormClosed" /> a link that leads to no Form taking answers, and with <see cref="Refusal.FormNeedsSignIn" /> one to a Form that only people signed in may send.
/// </summary>
[RemoteService]
public interface IPublicFormService
{
    /// <summary>The Public form whose link has <paramref name="key" />.</summary>
    [AllowAnonymous]
    Task<PublicFormView> GetPublicFormAsync(Guid key, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes an Outside request of the answers, refusing them as <see cref="IFormService.SendAsync" /> does, and a name or email that is missing or wrong. For someone signed in
    ///     it is <see cref="IFormService.SendAsync" />, with its refusals, and refuses with <see cref="Refusal.AuthenticatorCodeNotSet" /> while they must still add an authenticator code.
    /// </summary>
    [AllowAnonymous]
    Task<PublicFormReceipt> SendPublicFormAsync(PublicFormSubmission submission, CancellationToken cancellationToken);
}
