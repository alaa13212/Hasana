using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.SignIn;

/// <summary>The organisation's sign-in provider and password sign-in; every call refuses anyone but a workspace admin.</summary>
[RemoteService]
public interface ISignInProviderService
{
    /// <summary>The connected sign-in provider and whether password sign-in is on.</summary>
    Task<SignInProviderSettings> GetSettingsAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Connects the sign-in provider in <paramref name="form" />, replacing the one connected before; refuses with
    ///     <see cref="Refusal.ProviderUnreachable" /> when its configuration cannot be read.
    /// </summary>
    Task<SignInProviderSettings> ConnectAsync(SignInProviderForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Turns password sign-in on or off; turning it off refuses with <see cref="Refusal.ProviderSignInNotTried" />
    ///     until the admin asking has signed in through the connected provider. While it is off, a session or agent
    ///     connection that came from a password ends at its next re-check.
    /// </summary>
    Task<SignInProviderSettings> SwitchPasswordSignInAsync(PasswordSignInSwitch change, CancellationToken cancellationToken);
}
