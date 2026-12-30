using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.SignIn;

[RemoteService]
public interface ISignInService
{
    /// <summary>Whether the install is set up, how people sign in, and who this browser's session belongs to.</summary>
    [AllowAnonymous]
    Task<SignInState> GetStateAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Starts a session for the person whose password account this is, or refuses with <see cref="Refusal.WrongEmailOrPassword" />, with <see cref="Refusal.TooManySignInAttempts" /> for a minute after the last of ten or more wrong passwords in a row, whatever the email,
    ///     with <see cref="Refusal.MissingEmail" /> or <see cref="Refusal.MissingPassword" /> when either is blank, with <see cref="Refusal.PasswordSignInOff" /> while password sign-in is off, or with <see cref="Refusal.ProviderSignInNeeded" />
    ///     while the provider's groups are the Team source, unless the person is a workspace admin and the provider fails.
    /// </summary>
    [AllowAnonymous]
    Task SignInAsync(PasswordSignIn signIn, CancellationToken cancellationToken);

    /// <summary>Ends this browser's session, if it has one.</summary>
    [AllowAnonymous]
    Task SignOutAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Starts signing this browser in through the sign-in provider: the address to send the browser to. Refuses with
    ///     <see cref="Refusal.NoSignInProvider" /> when none is connected.
    /// </summary>
    [AllowAnonymous]
    [SecretAnswer]
    Task<string> StartProviderSignInAsync(ProviderSignInStart start, CancellationToken cancellationToken);

    /// <summary>
    ///     Finishes the provider sign-in this browser started: starts a session for the person with the provider account, joining the person with its verified email on first sign-in,
    ///     or creating one when nobody has it. A sign-in that was to approve an agent connects it instead. Answers where the browser goes next: the page asked for before
    ///     a sign-in that started a session, or the address of the agent's program.
    /// </summary>
    [AllowAnonymous]
    [SecretAnswer]
    Task<FinishedProviderSignIn> FinishProviderSignInAsync(ProviderSignInFinish finish, CancellationToken cancellationToken);

    /// <summary>
    ///     Starts a session for the workspace admin a one-time admin sign-in link names, or refuses with
    ///     <see cref="Refusal.InvalidAdminSignInLink" />.
    /// </summary>
    [AllowAnonymous]
    Task SignInWithAdminSignInLinkAsync(OpenedAdminSignInLink link, CancellationToken cancellationToken);
}
