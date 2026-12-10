using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.SignIn;

/// <summary>A one-time link that signs a workspace admin in, issued on the server; only its token's hash is kept.</summary>
[Index(nameof(TokenHash), IsUnique = true)]
public sealed class AdminSignInLink
{
    public long Id { get; set; }

    public long PersonId { get; set; }

    [StringLength(TokenHashes.LENGTH)] public string TokenHash { get; set; } = string.Empty;

    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>When the link signed its admin in, or null while unused.</summary>
    public DateTimeOffset? UsedAt { get; set; }

    public Person Person { get; set; } = null!;
}
