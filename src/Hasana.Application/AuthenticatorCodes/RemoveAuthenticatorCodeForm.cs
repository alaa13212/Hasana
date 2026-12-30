namespace Hasana.Application.AuthenticatorCodes;

/// <summary>The code the person's authenticator app shows now, blank where <see cref="AuthenticatorCodeStatus.IsCodeAsked" /> is not so.</summary>
public sealed class RemoveAuthenticatorCodeForm
{
    public string Code { get; set; } = string.Empty;
}
