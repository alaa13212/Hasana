using Hasana.Application.Validation;
using Hasana.Domain.Localisation;

namespace Hasana.Application.Invites;

/// <summary>What the invited person sends to accept their invite.</summary>
public sealed class AcceptInviteForm
{
    /// <summary>The secret from the invite's link.</summary>
    public string Token { get; set; } = string.Empty;

    /// <summary>The password of the person's new password account.</summary>
    [LongEnoughPassword]
    public string Password { get; set; } = string.Empty;

    /// <summary>The language the person reads Hasana in, which their emails and notices use; null when the code sent names no listed language.</summary>
    [ListedLanguage]
    public Language? Language { get; set; } = Language.WORKSPACE_DEFAULT;
}
