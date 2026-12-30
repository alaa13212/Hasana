using System.ComponentModel.DataAnnotations;
using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Invites;

/// <summary>
///     An invite waiting for its person to set a password; removed once it is accepted or cancelled, or its person is deactivated, first signs in through the sign-in provider or gets another
///     email there.
/// </summary>
[Index(nameof(PersonId), IsUnique = true)]
[Index(nameof(TokenHash), IsUnique = true)]
public sealed class Invite : IPasswordLink
{
    public long Id { get; set; }

    /// <summary>The person invited.</summary>
    public long PersonId { get; set; }

    /// <summary>The workspace admin who last sent the invite.</summary>
    public long InvitedById { get; set; }

    /// <summary>The <see cref="SecretToken.Hash" /> of the link last sent.</summary>
    [StringLength(SecretToken.HASH_LENGTH)] public string TokenHash { get; set; } = string.Empty;

    public DateTimeOffset SentAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public Person Person { get; set; } = null!;

    public Person InvitedBy { get; set; } = null!;

    /// <summary>Whether <see cref="InvitedBy" /> is an active workspace admin; the link works only while they are.</summary>
    public bool IsSenderAdmin => InvitedBy is { IsWorkspaceAdmin: true, IsDeactivated: false };

    long? IPasswordLink.NeededAdminId => InvitedById;

    bool IPasswordLink.ShouldEndOtherAccess => false;

    bool IPasswordLink.IsCurrentEmailNeeded => false;

    public bool IsExpiredAt(DateTimeOffset now) => ExpiresAt <= now;
}
