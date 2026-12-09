using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.SignIn;

[RemoteService]
public interface ISignInService
{
    /// <summary>Whether the install is set up, and who this browser's session belongs to.</summary>
    [AllowAnonymous]
    Task<SignInState> GetStateAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Starts a session for the person whose password account this is, or refuses with
    ///     <see cref="Refusal.WrongEmailOrPassword" />.
    /// </summary>
    [AllowAnonymous]
    Task SignInAsync(PasswordSignIn signIn, CancellationToken cancellationToken);

    /// <summary>Ends this browser's session, if it has one.</summary>
    [AllowAnonymous]
    Task SignOutAsync(CancellationToken cancellationToken);
}
