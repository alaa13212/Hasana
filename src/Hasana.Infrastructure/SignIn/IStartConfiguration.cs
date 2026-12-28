using Hasana.Application.Refusals;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Hasana.Infrastructure.SignIn;

/// <summary>The sign-in provider's configuration as every start of a provider sign-in shares it, read from the provider at most once at a time.</summary>
internal interface IStartConfiguration
{
    /// <summary>
    ///     The configuration of the provider at <paramref name="issuer" />, at most <see cref="StartConfiguration.KEPT_FOR" /> old; refuses with
    ///     <see cref="Refusal.ProviderUnreachable" /> when it cannot be read or gives no https token address, or did so less than <see cref="StartConfiguration.FAILURE_KEPT_FOR" /> ago.
    /// </summary>
    Task<OpenIdConnectConfiguration> ReadAsync(string issuer, CancellationToken cancellationToken);

    /// <summary>Has the next start read the configuration afresh.</summary>
    void Forget();
}
