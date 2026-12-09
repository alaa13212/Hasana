using Hasana.Domain.SignIn;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Hasana.Infrastructure.SignIn;

/// <summary>The connected sign-in provider ready to sign people in: its row, its configuration and Hasana's client secret.</summary>
internal sealed class OpenedProvider(SignInProvider provider, OpenIdConnectConfiguration configuration, string clientSecret)
{
    public SignInProvider Provider { get; } = provider;

    public OpenIdConnectConfiguration Configuration { get; } = configuration;

    public string ClientId => Provider.ClientId;

    public string ClientSecret { get; } = clientSecret;
}
