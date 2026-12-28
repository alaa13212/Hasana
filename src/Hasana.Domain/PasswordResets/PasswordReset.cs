using System.ComponentModel.DataAnnotations;
using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.PasswordResets;

/// <summary>A password reset link emailed to a person with a password account; removed once used.</summary>
[Index(nameof(PersonId), IsUnique = true)]
[Index(nameof(TokenHash), IsUnique = true)]
public sealed class PasswordReset : IPasswordLink
{
    public long Id { get; set; }

    public long PersonId { get; set; }

    /// <summary>The <see cref="SecretToken.Hash" /> of the link last emailed.</summary>
    [StringLength(SecretToken.HASH_LENGTH)] public string TokenHash { get; set; } = string.Empty;

    /// <summary>When emailing the link began, or null when sending the email failed.</summary>
    public DateTimeOffset? EmailedAt { get; set; }

    /// <summary>Whether the email server took the email with the link.</summary>
    public bool IsHandedOver { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public Person Person { get; set; } = null!;

    long? IPasswordLink.NeededAdminId => null;

    bool IPasswordLink.ShouldEndOtherAccess => true;

    bool IPasswordLink.IsCurrentEmailNeeded => true;

    public bool IsExpiredAt(DateTimeOffset now) => ExpiresAt <= now;
}
