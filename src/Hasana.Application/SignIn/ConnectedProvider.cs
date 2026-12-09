using Hasana.Domain.SignIn;

namespace Hasana.Application.SignIn;

/// <summary>The connected sign-in provider, without its client secret; its issuer as the provider's configuration states it.</summary>
/// <param name="HasRefreshTokens">Whether the provider offers refresh tokens.</param>
public sealed record ConnectedProvider(string Issuer, string ClientId, IReadOnlyList<string> AllowedDomains, bool HasRefreshTokens)
{
    /// <summary>What <paramref name="provider" /> shows about its connection, without its secret.</summary>
    public static ConnectedProvider From(SignInProvider provider) => new(provider.Issuer, provider.ClientId, provider.AllowedDomains, provider.HasRefreshTokens);
}
