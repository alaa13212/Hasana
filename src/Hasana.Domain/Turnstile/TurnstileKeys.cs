using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Hasana.Domain.Turnstile;

/// <summary>The organisation's keys to Cloudflare Turnstile, which checks people without an account on every Public form; one row at most.</summary>
public sealed class TurnstileKeys
{
    /// <summary>The id of the one row.</summary>
    public const int ID = 1;

    public const int MAX_SITE_KEY_LENGTH = 100;

    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int Id { get; set; } = ID;

    /// <summary>The key browsers show the check with, which anyone may see.</summary>
    [StringLength(MAX_SITE_KEY_LENGTH)] public string SiteKey { get; set; } = string.Empty;

    /// <summary>The secret Hasana asks Cloudflare with, encrypted at rest.</summary>
    public string EncryptedSecret { get; set; } = string.Empty;

    public TurnstileKeyState State { get; set; }
}
