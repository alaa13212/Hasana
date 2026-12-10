namespace Hasana.Application.Invites;

/// <param name="Id">The invite's id, which resends it.</param>
/// <param name="Token">The secret in the invite's link; the link is <see cref="InviteLink.PathOf" /> this token.</param>
/// <param name="IsEmailed">Whether the link was emailed; when not, the workspace admin passes the link on themselves.</param>
public sealed record SentInvite(long Id, string Token, bool IsEmailed);
