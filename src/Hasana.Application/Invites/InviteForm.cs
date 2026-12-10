using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Invites;

/// <summary>Who a workspace admin invites.</summary>
public sealed class InviteForm
{
    [ValidDisplayName(Refusal.MissingName)]
    public string Name { get; set; } = string.Empty;

    /// <summary>The email the person will sign in with.</summary>
    [ValidEmailAddress]
    public string Email { get; set; } = string.Empty;
}
