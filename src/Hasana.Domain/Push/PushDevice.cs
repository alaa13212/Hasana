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

    /// <summary>The most devices one person has push on for.</summary>
    public const int MAX_PER_PERSON = 20;

    /// <summary>How long after its last use a device goes quiet.</summary>
    public static readonly TimeSpan QUIET_AFTER = TimeSpan.FromDays(3);

    public long Id { get; set; }

    public long PersonId { get; set; }

    /// <summary>The key the browser's own cookie holds, which tells it from every other browser.</summary>
    public Guid BrowserKey { get; set; }

    /// <summary>The address at the push service that reaches the device; null from when the service no longer knows it, or a re-check there failed, until its person next opens Hasana there.</summary>
    [StringLength(MAX_ADDRESS_LENGTH)] public string? Address { get; set; }

    /// <summary>The device's public key messages are encrypted for, as Base64URL text.</summary>
    [StringLength(MAX_KEY_LENGTH)] public string PublicKey { get; set; } = string.Empty;

    /// <summary>The secret the device shares with Hasana, as Base64URL text.</summary>
    [StringLength(MAX_KEY_LENGTH)] public string Secret { get; set; } = string.Empty;

    public PushBrowser Browser { get; set; }

    public PushSystem System { get; set; }

    /// <summary>When its person last opened Hasana, or a message from it, on the device.</summary>
    public DateTimeOffset LastUsedAt { get; set; }

    public Person Person { get; set; } = null!;

    /// <summary>Whether the device gets no messages at <paramref name="now" />, until its person next opens Hasana there.</summary>
    public bool IsQuiet(DateTimeOffset now) => Address is null || now - LastUsedAt >= QUIET_AFTER;
}
