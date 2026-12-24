namespace Hasana.Application.AuthenticatorCodes;

/// <summary>A secret from <see cref="IAuthenticatorCodeService.StartSetupAsync" />, the person's current password and the code their app shows for the secret.</summary>
public sealed class AddAuthenticatorCodeForm
{
    public string Secret { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;
}
