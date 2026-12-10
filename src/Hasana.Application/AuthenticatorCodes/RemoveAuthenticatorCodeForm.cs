namespace Hasana.Application.AuthenticatorCodes;

/// <summary>The code the person's authenticator app shows now.</summary>
public sealed class RemoveAuthenticatorCodeForm
{
    public string Code { get; set; } = string.Empty;
}
