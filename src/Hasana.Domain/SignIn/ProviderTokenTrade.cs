using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.SignIn;

/// <summary>
///     A provider refresh token a session re-check traded, with the token the provider gave for it, kept for
///     <see cref="REUSE_WINDOW" /> so the session's other requests still holding the traded token go on with the new one.
/// </summary>
[Index(nameof(TradedTokenHash), IsUnique = true)]
[Index(nameof(TradedAt))]
public sealed class ProviderTokenTrade
{
    /// <summary>How long after a trade a request holding the traded token goes on with the token given for it.</summary>
    public static readonly TimeSpan REUSE_WINDOW = TimeSpan.FromMinutes(1);

    public long Id { get; set; }

    /// <summary>The <see cref="TokenHashes.Of" /> of the refresh token traded.</summary>
    [StringLength(TokenHashes.LENGTH)] public string TradedTokenHash { get; set; } = string.Empty;

    /// <summary>The refresh token the provider gave for it, encrypted as an organisation secret.</summary>
    public string EncryptedGivenToken { get; set; } = string.Empty;

    public DateTimeOffset TradedAt { get; set; }

    /// <summary>When the trade read the person's groups and set their roles from them, or null when it did not.</summary>
    public DateTimeOffset? GroupsReadAt { get; set; }
}
