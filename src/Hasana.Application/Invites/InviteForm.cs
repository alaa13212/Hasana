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

    /// <summary>
    ///     The person the workspace admin confirmed the invite is for, who must still have the email; null when they confirmed nobody, which is
    ///     refused with an <see cref="UnconfirmedInviteException" /> when the email is that of a person who joined through a sign-in provider and has no password.
    /// </summary>
    public long? ConfirmedPersonId { get; set; }
}
