using Hasana.Domain.Invites;

namespace Hasana.Application.Invites;

/// <param name="Name">The name of the person invited, as Hasana has it.</param>
/// <param name="Token">The secret in the invite's link; the link is <see cref="InviteLink.PathOf" /> this token.</param>
/// <param name="IsEmailed">Whether the link was emailed; when not, the workspace admin passes the link on themselves.</param>
public sealed record SentInvite(long Id, string Name, string Token, bool IsEmailed)
{
    /// <summary><paramref name="invite" /> as <paramref name="link" /> was just made for it.</summary>
    public static SentInvite From(Invite invite, SentInviteLink link) => new(invite.Id, invite.Person.Name, link.Token, link.IsEmailed);
}

/// <summary>The link of a sent invite: its secret and whether it was emailed.</summary>
public readonly record struct SentInviteLink(string Token, bool IsEmailed);
