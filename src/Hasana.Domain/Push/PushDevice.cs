using System.ComponentModel.DataAnnotations;
using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Push;

/// <summary>A browser on one device where a person turned push on, with the keys only that browser reads messages with.</summary>
[Index(nameof(BrowserKey), IsUnique = true)]
[Index(nameof(Address), IsUnique = true)]
[Index(nameof(PersonId))]
public sealed class PushDevice
{
    /// <summary>The longest address of a push service kept.</summary>
    public const int MAX_ADDRESS_LENGTH = 2000;

    public const int MAX_KEY_LENGTH = 200;

    public long Id { get; set; }

    public long PersonId { get; set; }

    /// <summary>The key the browser's own cookie holds, which tells it from every other browser.</summary>
    public Guid BrowserKey { get; set; }

    /// <summary>The address at the push service that reaches the device; null from when the service no longer knows it until Hasana is next opened there.</summary>
    [StringLength(MAX_ADDRESS_LENGTH)] public string? Address { get; set; }

    /// <summary>The device's public key messages are encrypted for, as Base64URL text.</summary>
    [StringLength(MAX_KEY_LENGTH)] public string PublicKey { get; set; } = string.Empty;

    /// <summary>The secret the device shares with Hasana, as Base64URL text.</summary>
    [StringLength(MAX_KEY_LENGTH)] public string Secret { get; set; } = string.Empty;

    public PushBrowser Browser { get; set; }

    public PushSystem System { get; set; }

    public DateTimeOffset TurnedOnAt { get; set; }

    /// <summary>When Hasana was last opened on the device.</summary>
    public DateTimeOffset LastUsedAt { get; set; }

    public Person Person { get; set; } = null!;
}
