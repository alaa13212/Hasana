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
    ///     Connects the provider in <paramref name="form" />, replacing the one before, whose stored secret stays for an <see cref="SignInProviderForm.IsSecretKept" /> form. Refuses with
    ///     <see cref="Refusal.ProviderUnreachable" /> when its configuration cannot be read or gives no https token address, and with <see cref="Refusal.NoAdminCouldSignIn" /> when no workspace
    ///     admin could sign in. A session or agent connection from the provider whose person's email domain is no longer allowed ends at its next re-check.
    /// </summary>
    Task<SignInProviderSettings> ConnectAsync(SignInProviderForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Turns password sign-in on or off; turning it off refuses with <see cref="Refusal.ProviderSignInNotTried" /> until the admin asking has
    ///     signed in through the connected provider, and with <see cref="Refusal.NoAdminCouldSignIn" /> when it lets no workspace admin in.
    ///     While it is off, a session or agent connection that came from a password ends at its next re-check.
    /// </summary>
    Task<SignInProviderSettings> SwitchPasswordSignInAsync(PasswordSignInSwitch change, CancellationToken cancellationToken);

    /// <summary>
    ///     Disconnects the sign-in provider and forgets its client secret; refuses with the first of <see cref="SignInProviderSettings.DisconnectRefusals" />, if any.
    ///     A session or agent connection from the provider ends at its next re-check. People get their accounts back when a provider with the same issuer is connected next.
    /// </summary>
    Task<SignInProviderSettings> DisconnectAsync(CancellationToken cancellationToken);
}
