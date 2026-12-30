using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.SignIn;

namespace Hasana.Infrastructure.SignIn;

/// <summary>Connects the organisation's sign-in provider and opens it for sign-in.</summary>
internal interface IProviderConnections
{
    /// <summary>The connected provider, or null when none is.</summary>
    Task<SignInProvider?> FindAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Checks <paramref name="form" />, reads the provider's configuration and records the connection in the context,
    ///     unsaved. A provider with another issuer than the one before, connected or disconnected, unlinks every person, who joins again by verified email.
    /// </summary>
    Task<SignInProvider> ConnectAsync(SignInProviderForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Reads the connected provider's configuration afresh and decrypts its client secret, ready to sign people in;
    ///     refuses with <see cref="Refusal.NoSignInProvider" /> when none is connected and with <see cref="Refusal.ProviderSignInFailed" />
    ///     when the secret cannot be read.
    /// </summary>
    Task<OpenedProvider> OpenAsync(CancellationToken cancellationToken);

    /// <summary>Opens <paramref name="provider" />, as <see cref="FindAsync" /> found it, as <see cref="OpenAsync(CancellationToken)" /> opens the connected one.</summary>
    Task<OpenedProvider> OpenAsync(SignInProvider provider, CancellationToken cancellationToken);

    /// <summary>
    ///     Opens the connected provider as <see cref="OpenAsync(CancellationToken)" /> does, with the configuration of <see cref="IStartConfiguration" />,
    ///     to send a browser there.
    /// </summary>
    Task<OpenedProvider> OpenForStartAsync(CancellationToken cancellationToken);
}
