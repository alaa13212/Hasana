using Hasana.Domain.SignIn;

namespace Hasana.Application.SignIn;

/// <summary>The connected sign-in provider, without its client secret; its issuer as the provider's configuration states it.</summary>
/// <param name="HasRefreshTokens">Whether the last sign-in of every active person who signed in through the provider brought a refresh token, or, while there is none, whether its configuration offers them.</param>
public sealed record ConnectedProvider(string Issuer, string ClientId, IReadOnlyList<string> AllowedDomains, bool HasRefreshTokens)
{
    /// <summary>What <paramref name="provider" />, whose sign-ins bring refresh tokens as <paramref name="hasRefreshTokens" /> says, shows about its connection, without its secret.</summary>
    public static ConnectedProvider From(SignInProvider provider, bool hasRefreshTokens) => new(provider.Issuer, provider.ClientId, provider.AllowedDomains, hasRefreshTokens);
}
