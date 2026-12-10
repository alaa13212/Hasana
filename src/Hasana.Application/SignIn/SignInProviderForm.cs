using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.SignIn;

namespace Hasana.Application.SignIn;

/// <summary>What a workspace admin types to connect the organisation's one OpenID Connect sign-in provider.</summary>
public sealed class SignInProviderForm
{
    public const int MAX_CLIENT_SECRET_LENGTH = 2000;

    /// <summary>The provider's issuer address, such as https://login.alnoor.example.</summary>
    [IssuerAddress]
    public string Issuer { get; set; } = string.Empty;

    /// <summary>The client id the provider gave Hasana.</summary>
    [RequiredText(Refusal.MissingClientId, SignInProvider.MAX_CLIENT_ID_LENGTH)]
    public string ClientId { get; set; } = string.Empty;

    /// <summary>The client secret the provider gave Hasana; stored encrypted and never shown again.</summary>
    [RequiredText(Refusal.MissingClientSecret, MAX_CLIENT_SECRET_LENGTH)]
    public string ClientSecret { get; set; } = string.Empty;

    /// <summary>The email domains whose verified emails may sign in, separated by commas, such as alnoor.example.</summary>
    [AllowedDomains]
    public string AllowedDomains { get; set; } = string.Empty;
}
