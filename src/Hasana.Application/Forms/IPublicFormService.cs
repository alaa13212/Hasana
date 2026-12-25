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
    Task<PublicFormView> GetPublicFormAsync(Guid key, CancellationToken cancellationToken);

    /// <summary>A sum to work out before <see cref="SendPublicFormAsync" />, for one sending; refuses with <see cref="Refusal.TooManyFromConnection" /> too many calls from one connection.</summary>
    [AllowAnonymous]
    Task<SendingSum> GetSumAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Makes an Outside request of the answers, refusing them as <see cref="IFormService.SendAsync" /> does, and a name or email that is missing or wrong; refuses with
    ///     <see cref="Refusal.SendingNotChecked" /> one that fills in the hidden question or lacks the answer to a sum not used before. For someone signed in
    ///     it is <see cref="IFormService.SendAsync" />, with its refusals, and refuses with <see cref="Refusal.AuthenticatorCodeNotSet" /> while they must still add an authenticator code.
    /// </summary>
    [AllowAnonymous]
    Task<PublicFormReceipt> SendPublicFormAsync(PublicFormSubmission submission, CancellationToken cancellationToken);
}
