namespace Hasana.Application.AuthenticatorCodes;

/// <summary>A secret from <see cref="IAuthenticatorCodeService.StartSetupAsync" /> and the code the person's app shows for it.</summary>
public sealed class AddAuthenticatorCodeForm
{
    public string Secret { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;
}
