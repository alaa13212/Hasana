using Hasana.Application.Refusals;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Hasana.Infrastructure.SignIn;

/// <summary>Talks OpenID Connect to the sign-in provider: reads its configuration, redeems authorization codes and refresh tokens, and reads user info.</summary>
internal interface IProviderClient
{
    /// <summary>
    ///     Reads the configuration and signing keys of the provider at <paramref name="issuer" />; refuses with
    ///     <see cref="Refusal.ProviderUnreachable" /> when they cannot be read, name another issuer or give no https token endpoint, as a <see cref="ProviderFailingException" />
    ///     when there is no answer, a gateway says there is none, nothing is at the address, it redirects, another issuer is named, or there is no https token endpoint.
    /// </summary>
    Task<OpenIdConnectConfiguration> DiscoverAsync(string issuer, CancellationToken cancellationToken);

    /// <summary>
    ///     Redeems <paramref name="answer" />'s code at <paramref name="provider" /> and checks the ID token it returns;
    ///     refuses with <see cref="Refusal.ProviderSignInFailed" /> when either fails.
    /// </summary>
    Task<ProviderIdentity> RedeemAsync(OpenedProvider provider, ProviderAnswer answer, CancellationToken cancellationToken);

    /// <summary>
    ///     Trades <paramref name="refreshToken" /> at <paramref name="provider" />; refuses with
    ///     <see cref="Refusal.ProviderSignInFailed" /> when the provider no longer honours the token.
    /// </summary>
    Task<ProviderRefresh> RefreshAsync(OpenedProvider provider, string refreshToken, CancellationToken cancellationToken);

    /// <summary>
    ///     Who <paramref name="refresh" />'s ID token names, checked as at a sign-in except for the nonce, or null when it has none;
    ///     refuses with <see cref="Refusal.ProviderSignInFailed" /> when a check fails.
    /// </summary>
    Task<ProviderIdentity?> IdentifyAsync(OpenedProvider provider, ProviderRefresh refresh);

    /// <summary>The address <paramref name="userInfo" /> gives for the account's picture; null when it refuses the access token, is of another account or names none.</summary>
    Task<string?> ReadPictureAddressAsync(ProviderUserInfo userInfo, CancellationToken cancellationToken);

    /// <summary>
    ///     Whether <paramref name="provider" />'s token endpoint answers and takes Hasana's client id and secret, tried without a person signing in.
    ///     An answer that settles neither counts as taken.
    /// </summary>
    Task<bool> TakesClientAsync(OpenedProvider provider, CancellationToken cancellationToken);
}
