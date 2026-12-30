using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.PasswordChanges;

/// <summary>The password a signed-in person has and the one they want in its place.</summary>
public sealed class PasswordChangeForm
{
    [NotBlank(Refusal.WrongPassword)]
    public string CurrentPassword { get; set; } = string.Empty;

    [LongEnoughPassword]
    public string Password { get; set; } = string.Empty;
}
