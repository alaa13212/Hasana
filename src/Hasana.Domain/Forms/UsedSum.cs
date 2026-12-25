using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Forms;

/// <summary>A sum worked out for the sending of a Public form whose answer was used, kept for <see cref="KEPT_PAST_EXPIRY" /> after the answer is too old.</summary>
[Index(nameof(ExpiresAt))]
public sealed class UsedSum
{
    /// <summary>How long a used sum is kept past its expiry.</summary>
    public static readonly TimeSpan KEPT_PAST_EXPIRY = TimeSpan.FromMinutes(10);

    public Guid Id { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }
}
