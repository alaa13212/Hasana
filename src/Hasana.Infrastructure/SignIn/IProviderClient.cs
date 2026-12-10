using Hasana.Application.Refusals;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Hasana.Infrastructure.SignIn;

/// <summary>Talks OpenID Connect to the sign-in provider: reads its configuration and redeems authorization codes.</summary>
internal interface IProviderClient
{
    /// <summary>
    ///     Reads the configuration and signing keys of the provider at <paramref name="issuer" />; refuses with
    ///     <see cref="Refusal.ProviderUnreachable" /> when they cannot be read or name another issuer.
    /// </summary>
    Task<OpenIdConnectConfiguration> DiscoverAsync(string issuer, CancellationToken cancellationToken);

    /// <summary>
    ///     Redeems <paramref name="answer" />'s code at <paramref name="provider" /> and checks the ID token it returns;
    ///     refuses with <see cref="Refusal.ProviderSignInFailed" /> when either fails.
    /// </summary>
    Task<ProviderIdentity> RedeemAsync(OpenedProvider provider, ProviderAnswer answer, CancellationToken cancellationToken);
}
