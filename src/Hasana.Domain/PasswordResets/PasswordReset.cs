using System.ComponentModel.DataAnnotations;
using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.PasswordResets;

/// <summary>A password reset link for a person with a password account, emailed to them or copied by a workspace admin who passes it on; removed once used.</summary>
[Index(nameof(PersonId), IsUnique = true)]
[Index(nameof(TokenHash), IsUnique = true)]
public sealed class PasswordReset : IPasswordLink
{
    public long Id { get; set; }

    public long PersonId { get; set; }

    /// <summary>The <see cref="SecretToken.Hash" /> of the link last made.</summary>
    [StringLength(SecretToken.HASH_LENGTH)] public string TokenHash { get; set; } = string.Empty;

    /// <summary>When emailing the link began, or null when sending the email failed or a workspace admin copied the link.</summary>
    public DateTimeOffset? EmailedAt { get; set; }

    /// <summary>Whether the email server took the email with the link.</summary>
    public bool IsHandedOver { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>The workspace admin who copied the link to pass it on, or null for an emailed one.</summary>
    public long? CopiedById { get; set; }

    public Person Person { get; set; } = null!;

    /// <summary>The workspace admin who copied the link to pass it on, or null for an emailed one.</summary>
    public Person? CopiedBy { get; set; }

    long? IPasswordLink.NeededAdminId => CopiedById;

    bool IPasswordLink.ShouldEndOtherAccess => true;

    bool IPasswordLink.IsCurrentEmailNeeded => CopiedById is null;

    public bool IsExpiredAt(DateTimeOffset now) => ExpiresAt <= now;
}
