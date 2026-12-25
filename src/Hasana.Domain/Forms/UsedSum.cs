using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Forms;

/// <summary>A sum worked out for the sending of a Public form whose answer was used, kept until the answer would be too old anyway.</summary>
[Index(nameof(ExpiresAt))]
public sealed class UsedSum
{
    public Guid Id { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }
}
