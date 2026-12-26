using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.Forms;

/// <summary>
///     Shows and takes in Public forms for people without an account, saying nothing of the project, team or task behind them. Reading and sending refuse them with
///     <see cref="Refusal.FormClosed" /> a link to no Form taking answers, <see cref="Refusal.FormNeedsSignIn" /> one only people signed in may send, <see cref="Refusal.FormFullToday" /> one
///     that takes no more requests from outside today, and <see cref="Refusal.TooManyFromConnection" /> too many calls or requests from one internet connection.
/// </summary>
[RemoteService]
public interface IPublicFormService
{
    /// <summary>The Public form whose link has <paramref name="key" />.</summary>
    [AllowAnonymous]
    [SecretAnswer]
    Task<PublicFormView> GetPublicFormAsync(Guid key, CancellationToken cancellationToken);

    /// <summary>A sum to work out before <see cref="SendPublicFormAsync" />, for one sending; refuses with <see cref="Refusal.TooManyFromConnection" /> too many calls from one connection.</summary>
    [AllowAnonymous]
    Task<SendingSum> GetSumAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Makes an Outside request, refusing answers as <see cref="IFormService.SendAsync" /> does, a wrong or missing name or email, with <see cref="Refusal.SendingNotChecked" /> a filled hidden question or
    ///     no new sum, and with <see cref="Refusal.RobotCheckNotPassed" /> or <see cref="Refusal.RobotCheckUnreachable" /> a check of Cloudflare Turnstile not passed or not answered. For someone signed in
    ///     it is <see cref="IFormService.SendAsync" />, and refuses with <see cref="Refusal.AuthenticatorCodeNotSet" /> while they must still add an authenticator code.
    /// </summary>
    [AllowAnonymous]
    Task<PublicFormReceipt> SendPublicFormAsync(PublicFormSubmission submission, CancellationToken cancellationToken);
}
