using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.AuthenticatorCodes;

/// <summary>A secret from <see cref="IAuthenticatorCodeService.StartSetupAsync" />, the code their app shows for it and, in a session started with a password, the person's current one.</summary>
public sealed class AddAuthenticatorCodeForm
{
    public string Secret { get; set; } = string.Empty;

    /// <summary>Whether <see cref="Password" /> is asked for, as in <see cref="AuthenticatorCodeStatus.IsPasswordAsked" />; the server goes by the session instead.</summary>
    public bool IsPasswordAsked { get; set; }

    [NotBlank(Refusal.WrongPassword, When = nameof(IsPasswordAsked))]
    public string Password { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;
}
